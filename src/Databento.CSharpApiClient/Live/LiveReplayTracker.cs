using System;
using System.Collections.Generic;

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
        /// <summary>The longest replay asked for, an hour less than the gateway holds.</summary>
        internal static readonly TimeSpan Window = TimeSpan.FromHours(23);

        private static readonly TimeSpan Overlap = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(5);

        private readonly Dictionary<RType, SchemaPosition> positions = new Dictionary<RType, SchemaPosition>();

        /// <summary>Takes note that the gateway replays a subscription from the start its caller gave, so a drop before the replay finishes starts it over.</summary>
        /// <param name="subscription">The subscription, sent with its own start</param>
        public void ExpectReplay(LiveSubscription subscription)
        {
            subscription.MissingFrom = subscription.SentStart;
            this.PositionOf(RecordTypeOf(subscription.Schema)).Replaying.Add(subscription);
        }

        /// <summary>
        /// Sets each subscription's next start and has the records the caller has read left out until each schema's replay finishes. The starts are worked out before anything is sent, so an
        /// attempt that fails half-way leaves them as they were for the next one.
        /// </summary>
        /// <param name="subscriptions">The subscriptions to send again; those made with a snapshot get no start</param>
        /// <param name="lastHeard">When the last session was last heard from, from which records may be missing</param>
        /// <param name="now">The time now</param>
        public void PlanReplay(IReadOnlyList<LiveSubscription> subscriptions, DateTimeOffset lastHeard, DateTimeOffset now)
        {
            foreach(SchemaPosition position in this.positions.Values)
            {
                position.StartCounting();
            }

            foreach(LiveSubscription subscription in subscriptions)
            {
                if(subscription.Snapshot)
                {
                    continue;
                }

                SchemaPosition position = this.PositionOf(RecordTypeOf(subscription.Schema));
                if(subscription.MissingFrom == null)
                {
                    subscription.MissingFrom = lastHeard;
                    subscription.SentStart = StartOf(subscription, position);
                }

                // a start older than the window is moved into it when nothing from before is missing, as for a definition of days ago; otherwise the gateway is asked for all of it, and
                // refuses if it no longer holds it, so the loss is reported
                DateTimeOffset oldest = now - Window;
                if(subscription.SentStart < oldest && subscription.MissingFrom >= oldest)
                {
                    subscription.SentStart = oldest;
                }

                position.Replaying.Add(subscription);
                position.SkipsRead = true;
            }
        }

        /// <summary>Takes note that the subscriptions are sent again without a start, so they go on with live records only.</summary>
        /// <param name="subscriptions">The subscriptions to send again</param>
        public void CancelReplay(IReadOnlyList<LiveSubscription> subscriptions)
        {
            foreach(SchemaPosition position in this.positions.Values)
            {
                position.SkipsRead = false;
            }

            foreach(LiveSubscription subscription in subscriptions)
            {
                subscription.MissingFrom = null;
                this.PositionOf(RecordTypeOf(subscription.Schema)).Replaying.Remove(subscription);
            }
        }

        /// <summary>
        /// Takes note of a record from the gateway and says whether the caller gets it: <see langword="false"/> for a replayed one it has read. Mapping, system and error records always go to
        /// the caller, as do an order book snapshot's.
        /// </summary>
        /// <param name="record">The record read</param>
        public bool Accept(IRecord record)
        {
            if(record is SystemRecordDbn system)
            {
                if(system.Code == LiveSystemCode.ReplayCompleted)
                {
                    this.FinishReplay(system.Message);
                }

                return true;
            }

            if(record is SymbolMappingRecordDbn || record is ErrorRecordDbn || (record is MboRecordDbn mbo && (mbo.Flags & MessageInfoBits.Snapshot) != 0))
            {
                return true;
            }

            SchemaPosition schema = this.PositionOf(record.RecordType);
            DateTime time = ReplayTimeOf(record);
            if(time == DateTime.MinValue)
            {
                // it has no place among the others, and one read twice is better than one lost
                return true;
            }

            if(time > schema.Newest)
            {
                schema.Newest = time;
            }

            ulong key = ((ulong)record.PublisherId << 32) | record.InstrumentId;
            if(!schema.Instruments.TryGetValue(key, out InstrumentPosition last))
            {
                last = new InstrumentPosition();
                schema.Instruments.Add(key, last);
            }

            if(time > last.Time)
            {
                last.Time = time;
                last.Count = 1;
                last.Skipped = 1;
                return true;
            }

            if(time < last.Time)
            {
                return !schema.SkipsRead;
            }

            if(schema.SkipsRead && last.Skipped < last.Count)
            {
                last.Skipped++;
                return false;
            }

            last.Count++;
            last.Skipped++;
            return true;
        }

        /// <summary>A second before the schema's newest record, but no earlier than the subscription was made, by a clock that may be a few seconds fast.</summary>
        private static DateTimeOffset StartOf(LiveSubscription subscription, SchemaPosition position)
        {
            DateTimeOffset made = BarStart(subscription.Schema, subscription.SubscribedAt - ClockMargin);
            if(position.Newest == DateTime.MinValue)
            {
                return made;
            }

            DateTimeOffset newest = new DateTimeOffset(position.Newest, TimeSpan.Zero) - Overlap;
            return newest > made ? newest : made;
        }

        private void FinishReplay(string message)
        {
            foreach(KeyValuePair<RType, SchemaPosition> position in this.positions)
            {
                if(IsFinishOf(message, position.Key))
                {
                    position.Value.SkipsRead = false;
                    foreach(LiveSubscription subscription in position.Value.Replaying)
                    {
                        subscription.MissingFrom = null;
                    }

                    position.Value.Replaying.Clear();
                }
            }
        }

        /// <summary>Whether the gateway's message, such as <c>Finished trades replay</c>, names the schema of the record type.</summary>
        private static bool IsFinishOf(string message, RType recordType)
        {
            string[] words = (message ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words.Length == 3 && RecordTypeOf(words[1]) == recordType;
        }

        private SchemaPosition PositionOf(RType recordType)
        {
            // tbbo comes with mbp-1's type up to DBN version 3 and with its own after; a session has only one of the two
            RType key = recordType == RType.Tbbo ? RType.Mbp1 : recordType;
            if(!this.positions.TryGetValue(key, out SchemaPosition position))
            {
                position = new SchemaPosition();
                this.positions.Add(key, position);
            }

            return position;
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

        /// <summary>The start of the bar in progress at a time, whose event time is its start, so the first bar after subscribing is replayed too; for other schemas the time itself.</summary>
        private static DateTimeOffset BarStart(string schema, DateTimeOffset time)
        {
            long period = schema switch
            {
                Schema.Ohlcv1Sec => TimeSpan.TicksPerSecond,
                Schema.Ohlcv1Min => TimeSpan.TicksPerMinute,
                Schema.Ohlcv1Hour => TimeSpan.TicksPerHour,
                Schema.Ohlcv1Day => TimeSpan.TicksPerDay,
                Schema.OhlcvEod => TimeSpan.TicksPerDay,
                _ => 1,
            };
            return time.AddTicks(-(time.UtcTicks % period));
        }

        /// <summary>A schema's place: its newest record's time, as the gateway filters a replay by, and each instrument's.</summary>
        private sealed class SchemaPosition
        {
            public DateTime Newest { get; set; }

            /// <summary>Gets the subscriptions the gateway is replaying, until it says the schema's replay finished.</summary>
            public HashSet<LiveSubscription> Replaying { get; } = new HashSet<LiveSubscription>();

            /// <summary>Gets or sets whether records the caller has read are left out, from a reconnect until its replay finishes.</summary>
            public bool SkipsRead { get; set; }

            public Dictionary<ulong, InstrumentPosition> Instruments { get; } = new Dictionary<ulong, InstrumentPosition>();

            /// <summary>Counts from zero the records at each instrument's last time, as a new session's replay sends them again.</summary>
            public void StartCounting()
            {
                foreach(InstrumentPosition instrument in this.Instruments.Values)
                {
                    instrument.Skipped = 0;
                }
            }
        }

        /// <summary>An instrument's place in a schema: its last record's time, how many had it, and how many of those the current session has sent.</summary>
        private sealed class InstrumentPosition
        {
            public DateTime Time { get; set; }

            public int Count { get; set; }

            public int Skipped { get; set; }
        }
    }
}
