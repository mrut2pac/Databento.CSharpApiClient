using System;
using System.Collections.Generic;
using System.Linq;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// Where the caller's reading stands in each schema, so a reconnect can ask the gateway to replay from there, and leave out the replayed records the caller has read. An instrument's records
    /// come in the order of their event time, so its last one's, and how many had that same time, tell which are new, as Databento advises; the receive time does not, since each gateway
    /// stamps its own. Between instruments the order is not strict, so a replay starts a second before the schema's newest record.
    /// </summary>
    /// <remarks>
    /// Not thread-safe: the client uses it before the session starts, from its one reader, and while it reconnects, when nothing is being read.
    /// </remarks>
    internal sealed class LiveReplayTracker
    {
        /// <summary>
        /// The longest replay asked for, an hour less than the gateway holds.
        /// </summary>
        internal static readonly TimeSpan ReplayWindow = TimeSpan.FromHours(23);

        private static readonly TimeSpan ReplayOverlap = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(5);

        private readonly Dictionary<RType, SchemaPosition> schemaPositions = new Dictionary<RType, SchemaPosition>();
        private readonly HashSet<string> unsubscribedSchemas = new HashSet<string>(StringComparer.Ordinal);
        private int finishedReplayCount;

        /// <summary>
        /// Gets whether the gateway may still be replaying on this session.
        /// </summary>
        public bool IsReplaying => this.schemaPositions.Values.Any(schemaPosition => schemaPosition.ReplayingSubscriptions.Count > 0);

        /// <summary>
        /// Forgets the last session's replays, which ended with it: each of the new session's own is noted as it is asked for.
        /// </summary>
        public void BeginSession()
        {
            this.finishedReplayCount = 0;
            foreach(SchemaPosition schemaPosition in this.schemaPositions.Values)
            {
                schemaPosition.SkipsReadRecords = false;
                schemaPosition.ReplayingSubscriptions.Clear();
            }
        }

        /// <summary>
        /// Takes note that symbols of a schema were unsubscribed, so an instrument subscribed again may have missed records older than its last one. Unlike the others this may be called while
        /// the records are read, and only under the client's send lock.
        /// </summary>
        /// <param name="schema">The schema</param>
        public void NoteUnsubscribed(string schema)
        {
            this.unsubscribedSchemas.Add(schema);
        }

        /// <summary>
        /// Forgets the replays of subscriptions without a symbol left, before the session starts: the gateway then replays nothing for them, and does not say it finished either. After the start
        /// it may have finished one before the unsubscribe reached it, so those are kept.
        /// </summary>
        public void ForgetUnsubscribedReplays()
        {
            foreach(SchemaPosition schemaPosition in this.schemaPositions.Values)
            {
                schemaPosition.ReplayingSubscriptions.RemoveWhere(subscription => subscription.Symbols.Count == 0);
            }
        }

        /// <summary>
        /// Takes note that the gateway replays a subscription from the start its caller gave, so a drop before the replay finishes starts it over.
        /// </summary>
        /// <param name="subscription">The subscription, sent with its own start</param>
        public void ExpectReplay(LiveSubscription subscription)
        {
            subscription.MissingFrom = subscription.SentStart;
            this.PositionOf(RecordTypeOf(subscription.Schema)).ReplayingSubscriptions.Add(subscription);
        }

        /// <summary>
        /// Sets each subscription's next start and has the records the caller has read left out until each schema's replay finishes.
        /// The starts are worked out before anything is sent, so an attempt that fails half-way leaves them as they were for the next one.
        /// </summary>
        /// <param name="subscriptions">The subscriptions to send again; those made with a snapshot get no start</param>
        /// <param name="lastHeard">When the last session was last heard from, from which records may be missing</param>
        /// <param name="now">The time now</param>
        public void PlanReplay(IReadOnlyList<LiveSubscription> subscriptions, DateTimeOffset lastHeard, DateTimeOffset now)
        {
            foreach(SchemaPosition schemaPosition in this.schemaPositions.Values)
            {
                schemaPosition.StartCounting();
            }

            foreach(LiveSubscription subscription in subscriptions)
            {
                if(subscription.IsMadeWithSnapshot)
                {
                    continue;
                }

                SchemaPosition schemaPosition = this.PositionOf(RecordTypeOf(subscription.Schema));
                if(subscription.MissingFrom == null)
                {
                    subscription.MissingFrom = lastHeard;
                    subscription.SentStart = StartOf(subscription, schemaPosition);
                }

                // a start older than the window is moved into it when nothing from before is missing, as for a definition of days ago; otherwise the gateway is asked for all of it, and
                // refuses if it no longer holds it, so the loss is reported
                DateTimeOffset oldest = now - ReplayWindow;
                if(subscription.SentStart < oldest && subscription.MissingFrom >= oldest)
                {
                    subscription.SentStart = oldest;
                }

                // a subscription its caller made on this session with its own start may ask for records missed while its symbol was unsubscribed, which look like read ones: then none are left out,
                // since one read twice is better than one lost
                bool mayReplayMissedRecords = this.unsubscribedSchemas.Contains(subscription.Schema)
                    && schemaPosition.ReplayingSubscriptions.Any(replayingSubscription => !subscriptions.Contains(replayingSubscription));
                schemaPosition.ReplayingSubscriptions.Add(subscription);
                schemaPosition.SkipsReadRecords = !mayReplayMissedRecords;
            }
        }

        /// <summary>
        /// Takes note that the subscriptions are sent again without a start, so they go on with live records only.
        /// </summary>
        /// <param name="subscriptions">The subscriptions to send again</param>
        public void CancelReplay(IReadOnlyList<LiveSubscription> subscriptions)
        {
            foreach(SchemaPosition schemaPosition in this.schemaPositions.Values)
            {
                schemaPosition.SkipsReadRecords = false;
            }

            foreach(LiveSubscription subscription in subscriptions)
            {
                subscription.MissingFrom = null;
                this.PositionOf(RecordTypeOf(subscription.Schema)).ReplayingSubscriptions.Remove(subscription);
            }
        }

        /// <summary>
        /// Takes note of a record from the gateway and says whether the caller gets it: <see langword="false"/> for a replayed one it has read.
        /// Mapping, system and error records always go to the caller, as do an order book snapshot's.
        /// </summary>
        /// <param name="record">The record read</param>
        public bool Accept(IRecord record)
        {
            if(record is SystemRecordDbn system)
            {
                if(system.Code == LiveSystemCode.ReplayCompleted)
                {
                    this.FinishReplay();
                }

                return true;
            }

            if(record is SymbolMappingRecordDbn || record is ErrorRecordDbn || (record is MboRecordDbn mbo && (mbo.Flags & MessageInfoBits.Snapshot) != 0))
            {
                return true;
            }

            SchemaPosition schemaPosition = this.PositionOf(record.RecordType);
            DateTime time = ReplayTimeOf(record);
            if(time == DateTime.MinValue)
            {
                // it has no place among the others, and one read twice is better than one lost
                return true;
            }

            if(time > schemaPosition.NewestTime)
            {
                schemaPosition.NewestTime = time;
            }

            ulong key = ((ulong)record.PublisherId << 32) | record.InstrumentId;
            if(!schemaPosition.InstrumentPositions.TryGetValue(key, out InstrumentPosition instrumentPosition))
            {
                instrumentPosition = new InstrumentPosition();
                schemaPosition.InstrumentPositions.Add(key, instrumentPosition);
            }

            if(time > instrumentPosition.LastTime)
            {
                instrumentPosition.LastTime = time;
                instrumentPosition.CountAtLastTime = 1;
                instrumentPosition.ResentAtLastTime = 1;
                return true;
            }

            if(time < instrumentPosition.LastTime)
            {
                return !schemaPosition.SkipsReadRecords;
            }

            if(schemaPosition.SkipsReadRecords && instrumentPosition.ResentAtLastTime < instrumentPosition.CountAtLastTime)
            {
                ++instrumentPosition.ResentAtLastTime;
                return false;
            }

            ++instrumentPosition.CountAtLastTime;
            ++instrumentPosition.ResentAtLastTime;
            return true;
        }

        /// <summary>
        /// A second before the schema's newest record, but no earlier than the subscription was made, by a clock that may be a few seconds fast.
        /// </summary>
        private static DateTimeOffset StartOf(LiveSubscription subscription, SchemaPosition schemaPosition)
        {
            DateTimeOffset earliestStart = BarStart(subscription.Schema, subscription.SubscribedAt - ClockMargin);
            if(schemaPosition.NewestTime == DateTime.MinValue)
            {
                return earliestStart;
            }

            DateTimeOffset newestStart = new DateTimeOffset(schemaPosition.NewestTime, TimeSpan.Zero) - ReplayOverlap;
            return newestStart > earliestStart ? newestStart : earliestStart;
        }

        /// <summary>
        /// Counts a schema's replay as finished. The gateway sends one such record for each schema that has a replay, whatever the number of its subscriptions, and only the record's text names the
        /// schema, so which one it was is not known: all are taken as finished once each schema has had its record. Until then a schema that is done already only goes on leaving out read records.
        /// </summary>
        private void FinishReplay()
        {
            ++this.finishedReplayCount;
            IEnumerable<LiveSubscription> replayingSubscriptions = this.schemaPositions.Values.SelectMany(schemaPosition => schemaPosition.ReplayingSubscriptions);
            if(this.finishedReplayCount < replayingSubscriptions.Select(subscription => subscription.Schema).Distinct(StringComparer.Ordinal).Count())
            {
                return;
            }

            foreach(SchemaPosition schemaPosition in this.schemaPositions.Values)
            {
                schemaPosition.SkipsReadRecords = false;
                foreach(LiveSubscription subscription in schemaPosition.ReplayingSubscriptions)
                {
                    subscription.MissingFrom = null;
                }

                schemaPosition.ReplayingSubscriptions.Clear();
            }
        }

        private SchemaPosition PositionOf(RType recordType)
        {
            // tbbo comes with mbp-1's type up to DBN version 3 and with its own after; a session has only one of the two
            RType key = recordType == RType.Tbbo ? RType.Mbp1 : recordType;
            if(!this.schemaPositions.TryGetValue(key, out SchemaPosition schemaPosition))
            {
                schemaPosition = new SchemaPosition();
                this.schemaPositions.Add(key, schemaPosition);
            }

            return schemaPosition;
        }

        private static RType RecordTypeOf(string schema)
        {
            return schema switch
            {
                Schema.Trades => RType.Mbp0,
                Schema.Mbp1 => RType.Mbp1,
                Schema.Tbbo => RType.Mbp1,
                Schema.Mbp10 => RType.Mbp10,
                Schema.Mbo => RType.Mbo,
                Schema.Ohlcv1Sec => RType.Ohlcv1S,
                Schema.Ohlcv1Min => RType.Ohlcv1M,
                Schema.Ohlcv1Hour => RType.Ohlcv1H,
                Schema.Ohlcv1Day => RType.Ohlcv1D,
                Schema.OhlcvEod => RType.OhlcvEod,
                Schema.Definition => RType.InstrumentDef,
                Schema.Status => RType.Status,
                Schema.Imbalance => RType.Imbalance,
                Schema.Statistics => RType.Statistics,
                Schema.Cmbp1 => RType.Cmbp1,
                Schema.ConsolidatedBBO1Sec => RType.Cbbo1S,
                Schema.ConsolidatedBBO1Min => RType.Cbbo1M,
                Schema.Tcbbo => RType.Tcbbo,
                Schema.Bbo1Sec => RType.Bbo1S,
                Schema.Bbo1Min => RType.Bbo1M,

                // one the decoder has no records for, so nothing is ever noted under it
                _ => RType.Error,
            };
        }

        /// <summary>
        /// The time the gateway filters a replay by: the event time, but for a quote bar the time received, which is the bar's end; its event time is its last trade's and may be hours old.
        /// <see cref="DateTime.MinValue"/> when it is undefined.
        /// </summary>
        private static DateTime ReplayTimeOf(IRecord record)
        {
            return record switch
            {
                BboRecordDbn bbo => bbo.TsReceivedUtc,
                CbboRecordDbn cbbo => cbbo.TsReceivedUtc,
                _ => record.TsEventUtc ?? DateTime.MinValue,
            };
        }

        /// <summary>
        /// The start of the bar in progress at a time, whose event time is its start, so the first bar after subscribing is replayed too; for other schemas the time itself.
        /// </summary>
        private static DateTimeOffset BarStart(string schema, DateTimeOffset time)
        {
            long barTicks = schema switch
            {
                Schema.Ohlcv1Sec => TimeSpan.TicksPerSecond,
                Schema.Ohlcv1Min => TimeSpan.TicksPerMinute,
                Schema.Ohlcv1Hour => TimeSpan.TicksPerHour,
                Schema.Ohlcv1Day => TimeSpan.TicksPerDay,
                Schema.OhlcvEod => TimeSpan.TicksPerDay,
                _ => 1,
            };
            return time.AddTicks(-(time.UtcTicks % barTicks));
        }

        /// <summary>
        /// A schema's place: its newest record's time, as the gateway filters a replay by, and each instrument's.
        /// </summary>
        private sealed class SchemaPosition
        {
            public DateTime NewestTime { get; set; }

            /// <summary>
            /// Gets the subscriptions the gateway is replaying, until it says the schema's replay finished.
            /// </summary>
            public HashSet<LiveSubscription> ReplayingSubscriptions { get; } = new HashSet<LiveSubscription>();

            /// <summary>
            /// Gets or sets whether records the caller has read are left out, from a reconnect until its replay finishes.
            /// </summary>
            public bool SkipsReadRecords { get; set; }

            public Dictionary<ulong, InstrumentPosition> InstrumentPositions { get; } = new Dictionary<ulong, InstrumentPosition>();

            /// <summary>
            /// Counts from zero the records at each instrument's last time, as a new session's replay sends them again.
            /// </summary>
            public void StartCounting()
            {
                foreach(InstrumentPosition instrumentPosition in this.InstrumentPositions.Values)
                {
                    instrumentPosition.ResentAtLastTime = 0;
                }
            }
        }

        /// <summary>
        /// An instrument's place in a schema: its last record's time, how many had it, and how many of those the current session has sent.
        /// </summary>
        private sealed class InstrumentPosition
        {
            public DateTime LastTime { get; set; }

            public int CountAtLastTime { get; set; }

            public int ResentAtLastTime { get; set; }
        }
    }
}
