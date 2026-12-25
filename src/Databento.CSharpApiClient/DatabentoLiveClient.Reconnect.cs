using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoLiveClient
    {
        // canceled by Dispose, so a wait to reconnect ends at once
        private readonly CancellationTokenSource disposeCancellation = new CancellationTokenSource();

        // null unless a reconnect replays the gap, when it is what tells a replayed record from a new one
        private readonly LiveReplayTracker replayTracker;
        private DateTimeOffset? failedAt;
        private DateTimeOffset? lastHeardAt;
        private int reconnectAttempts;

        // set when the gateway refused the replay of a reconnect made by hand, so the next one does not ask for the same again
        private bool wasReplayRefused;

        /// <summary>
        /// Raised after an automatic reconnect (<see cref="DatabentoLiveOptions.AutoReconnect"/>), before the new session's first record, from within the read and so possibly on a thread-pool
        /// thread: whether the records sent in between are replayed or lost, and whether new snapshots follow. It is raised again, with the gap lost, when the gateway then refuses the replay.
        /// A handler may subscribe. An exception it throws comes out of <see cref="ReadAllAsync"/>, with the new session left open, so it can be read again.
        /// </summary>
        public event EventHandler<LiveReconnectedEventArgs> Reconnected;

        /// <summary>
        /// Opens a new session with the same dataset's gateway, in the place of the client's last one, which is closed if it still is open: for callers that reconnect by themselves rather than
        /// with <see cref="DatabentoLiveOptions.AutoReconnect"/>. Then call <see cref="ResubscribeAsync"/>, <see cref="StartAsync"/> and <see cref="ReadAllAsync"/> again.
        /// </summary>
        /// <param name="cancellationToken">Cancels the connection and the authentication.</param>
        /// <exception cref="InvalidOperationException">The client was never connected, or <see cref="ReadAllAsync"/> is being read.</exception>
        /// <exception cref="DatabentoLiveException">As for <see cref="ConnectAsync"/>; the client can try again.</exception>
        /// <exception cref="TimeoutException">The connection or the authentication took longer than its timeout.</exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public async Task ReconnectAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            this.ThrowIfReading();
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                LiveSession previousSession;
                lock(this.stateLock)
                {
                    previousSession = this.session ?? throw new InvalidOperationException("Connect the client before reconnecting it.");
                    this.ThrowIfReading();

                    // under the gate, so a reading cannot begin on it in between
                    previousSession.Close();
                }

                this.NoteFailure(previousSession);
                this.reconnectAttempts = 0;
                await this.ConnectSessionAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.sendLock.Release();
            }
        }

        /// <summary>
        /// Sends the client's subscriptions again, in the order they were made, after <see cref="ReconnectAsync"/> and before <see cref="StartAsync"/>. They ask for the gap's records and for
        /// snapshots as <see cref="DatabentoLiveOptions.ReconnectReplay"/> and <see cref="DatabentoLiveOptions.ReconnectSnapshot"/> say; subscriptions made since the reconnect are left alone.
        /// Should the gateway then refuse the replay, <see cref="ReadAllAsync"/> gives its error record and fails, and the next reconnect asks for none.
        /// With <see cref="DatabentoLiveOptions.AutoReconnect"/> it reconnects without one instead, also when the start refused is that of a subscription made since the reconnect.
        /// </summary>
        /// <param name="cancellationToken">Cancels the sending, which then closes the session if part of it was sent.</param>
        /// <returns>Whether the records sent while disconnected are replayed; <see langword="false"/> when they are lost.</returns>
        /// <exception cref="InvalidOperationException">The client is not connected, its session is closed, it has started already, or its records are being read.</exception>
        /// <exception cref="DatabentoLiveException">The connection broke while sending (<see cref="LiveFailureReason.ConnectionClosed"/>); the session is then closed.</exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public async Task<bool> ResubscribeAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            this.ThrowIfReading();
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                LiveSession currentSession = this.OpenSession();
                if(currentSession.IsStarted)
                {
                    throw new InvalidOperationException("Resubscribe before starting the session: the gateway takes no subscription with a start, as a replay needs, after that.");
                }

                currentSession.ReplaysGap = await this.ResubscribeLockedAsync(currentSession, replayGap: !this.wasReplayRefused, cancellationToken).ConfigureAwait(false);
                this.wasReplayRefused = false;
                return currentSession.ReplaysGap;
            }
            finally
            {
                this.sendLock.Release();
            }
        }

        /// <summary>Throws while the records are being read, whose reader may be reconnecting itself and hold the send lock for as long as that takes.</summary>
        private void ThrowIfReading()
        {
            lock(this.stateLock)
            {
                if(this.isReading)
                {
                    throw new InvalidOperationException("The session's records are being read; end the reading before reconnecting by hand, or set AutoReconnect.");
                }
            }
        }

        /// <summary>Synchronous counterpart of <see cref="ReconnectAsync"/>.</summary>
        public void Reconnect()
        {
            this.ReconnectAsync().GetAwaiter().GetResult();
        }

        /// <summary>Synchronous counterpart of <see cref="ResubscribeAsync"/>.</summary>
        /// <returns>Whether the records sent while disconnected are replayed; <see langword="false"/> when they are lost.</returns>
        public bool Resubscribe()
        {
            return this.ResubscribeAsync().GetAwaiter().GetResult();
        }

        /// <summary>Gets or sets the wait before an attempt to reconnect, which the tests replace.</summary>
        internal Func<TimeSpan, CancellationToken, Task> DelayAsync { get; set; } = Task.Delay;

        /// <summary>Whether a failure of the session is one to reconnect after: the connection dropped or went silent, and not because the gateway ended the session with an error.</summary>
        private bool IsReconnectedAfter(LiveSession failedSession, DatabentoLiveException failure)
        {
            return this.options.AutoReconnect && !failedSession.EndedByError && (failure.Reason == LiveFailureReason.ConnectionClosed || failure.Reason == LiveFailureReason.HeartbeatTimeout);
        }

        /// <summary>
        /// Whether a record is the gateway refusing, or giving up, the replay this client asked for on reconnecting. A refused start has the code of any invalid subscription, and only its text tells
        /// it apart. So any such error is taken for one while the replay is not finished: if it was another, it comes again on the next session, which replays nothing, and ends the reading there.
        /// After an unsubscribe the error may be about that, and does not end the session; if it does end, the next one, which has unsubscribed nothing, tells.
        /// </summary>
        private bool IsRefusedReplay(LiveSession currentSession, IRecord record)
        {
            return currentSession.ReplaysGap
                && record is ErrorRecordDbn error
                && (error.Code == LiveErrorCode.ReplayDataAgedOut
                    || (error.Code == LiveErrorCode.InvalidSubscription && !currentSession.HasUnsubscribed && this.replayTracker.IsReplaying));
        }

        /// <summary>
        /// Connects a new session in the place of a failed one, subscribes and starts it, and raises <see cref="Reconnected"/>, trying again as the options say.
        /// The send lock is held throughout, waits included, so a subscription made meanwhile goes to the new session.
        /// </summary>
        /// <param name="failedSession">The session that failed, or whose replay was refused</param>
        /// <param name="failure">Its failure, or <see langword="null"/> when only its replay was refused; the new session then replays nothing, and is no further attempt</param>
        /// <param name="cancellationToken">Cancels the reconnecting</param>
        private async Task<LiveSession> ReconnectSessionAsync(LiveSession failedSession, DatabentoLiveException failure, CancellationToken cancellationToken)
        {
            LiveSession newSession;
            LiveReconnectedEventArgs eventArgs;
            using(CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.disposeCancellation.Token))
            {
                bool holdsSendLock = false;
                try
                {
                    await this.sendLock.WaitAsync(linkedCancellation.Token).ConfigureAwait(false);
                    holdsSendLock = true;
                    failedSession.Close();
                    bool replayGap = failure != null;
                    if(failure != null)
                    {
                        this.NoteFailure(failedSession);

                        // a silent session is closed only after the silence was waited out, which is no time it held
                        TimeSpan silentTime = failure.Reason == LiveFailureReason.HeartbeatTimeout ? this.SilenceTimeout : TimeSpan.Zero;
                        if(failedSession.ClosedAt - failedSession.StartedAt - silentTime > this.options.MaxReconnectDelay)
                        {
                            this.reconnectAttempts = 0;
                        }
                    }

                    Exception lastFailure = failure;
                    while(true)
                    {
                        if(lastFailure != null)
                        {
                            if(this.reconnectAttempts >= this.options.MaxReconnectAttempts)
                            {
                                ExceptionDispatchInfo.Capture(lastFailure).Throw();
                            }

                            this.reconnectAttempts++;
                        }
                        else
                        {
                            // without the replay it is no further attempt, but the first one after a reconnect by hand
                            this.reconnectAttempts = Math.Max(this.reconnectAttempts, 1);
                        }

                        await this.DelayAsync(this.DelayBeforeAttempt(lastFailure == null ? 1 : this.reconnectAttempts), linkedCancellation.Token).ConfigureAwait(false);
                        try
                        {
                            newSession = await this.ConnectSessionAsync(linkedCancellation.Token).ConfigureAwait(false);
                            newSession.ReplaysGap = await this.ResubscribeLockedAsync(newSession, replayGap, linkedCancellation.Token).ConfigureAwait(false);
                            await newSession.StartAsync(this.IsSubscribed(Schema.Tbbo), linkedCancellation.Token).ConfigureAwait(false);
                            this.Metadata = await newSession.ReadMetadataAsync(linkedCancellation.Token).ConfigureAwait(false);
                            break;
                        }
                        catch(Exception ex) when(IsRetried(ex))
                        {
                            lastFailure = ex;
                        }
                    }

                    newSession.FollowsSymbolError = failedSession.ClosedAfterSymbolError;
                    newSession.BeginReading();
                    bool isSnapshotResent = this.options.ReconnectSnapshot == ReconnectSnapshot.Resend && this.subscriptions.Exists(subscription => subscription.IsMadeWithSnapshot);
                    eventArgs = new LiveReconnectedEventArgs(this.failedAt.Value, this.GetUtcNow(), this.reconnectAttempts, newSession.ReplaysGap, isSnapshotResent);
                }
                catch(OperationCanceledException ex)
                {
                    ObjectDisposedException.ThrowIf(this.isDisposed, this);
                    throw new OperationCanceledException("Reconnecting to the live gateway was canceled.", ex, cancellationToken);
                }
                finally
                {
                    if(holdsSendLock)
                    {
                        this.sendLock.Release();
                    }
                }
            }

            return this.RaiseReconnected(newSession, eventArgs);
        }

        /// <summary>Raises <see cref="Reconnected"/>, with the send lock released so a handler can subscribe, and gives the session back; it ends the session's reading if a handler throws.</summary>
        private LiveSession RaiseReconnected(LiveSession newSession, LiveReconnectedEventArgs eventArgs)
        {
            try
            {
                this.Reconnected?.Invoke(this, eventArgs);
            }
            catch
            {
                newSession.EndReading();
                throw;
            }

            return newSession;
        }

        /// <summary>Whether an attempt's failure is worth another attempt. A refused login or a missing license is not: connecting again brings the same answer.</summary>
        private static bool IsRetried(Exception ex)
        {
            return ex is TimeoutException
                || (ex is DatabentoLiveException live
                    && (live.Reason == LiveFailureReason.ConnectionClosed || live.Reason == LiveFailureReason.HeartbeatTimeout || live.Reason == LiveFailureReason.GatewayError));
        }

        /// <summary>The wait before an attempt, the first being 1: the base delay doubled each time up to the maximum, and up to a quarter more at random.</summary>
        private TimeSpan DelayBeforeAttempt(int attempt)
        {
            double doubledMilliseconds = this.options.ReconnectBaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1);
            double cappedMilliseconds = Math.Min(doubledMilliseconds, this.options.MaxReconnectDelay.TotalMilliseconds);
            return TimeSpan.FromMilliseconds(cappedMilliseconds * (1 + (Random.Shared.NextDouble() / 4)));
        }

        /// <summary>Keeps when the last session that had started, not an attempt since, was closed, and when it was last heard from, from which records may be missing.</summary>
        private void NoteFailure(LiveSession failedSession)
        {
            if(failedSession.StartedAt.HasValue || this.failedAt == null)
            {
                this.failedAt = failedSession.ClosedAt;
                this.lastHeardAt = failedSession.LastHeardAt;
            }
        }

        /// <summary>Sends the subscriptions not made on the session itself, under the send lock, and says whether they replay the gap.</summary>
        private async Task<bool> ResubscribeLockedAsync(LiveSession targetSession, bool replayGap, CancellationToken cancellationToken)
        {
            // those made on the session itself, between ReconnectAsync and ResubscribeAsync, have been sent as their caller wanted
            List<LiveSubscription> unsentSubscriptions = this.subscriptions.FindAll(subscription => subscription.SentOnSession != targetSession);
            if(unsentSubscriptions.Count == 0)
            {
                return targetSession.ReplaysGap;
            }

            DateTimeOffset now = this.GetUtcNow();
            bool canReplay = this.replayTracker != null && replayGap && this.lastHeardAt.HasValue && now - this.lastHeardAt.Value <= LiveReplayTracker.ReplayWindow;
            if(canReplay)
            {
                this.replayTracker.PlanReplay(unsentSubscriptions, this.lastHeardAt.Value, now);
            }
            else
            {
                this.replayTracker?.CancelReplay(unsentSubscriptions);
                unsentSubscriptions.ForEach(subscription => subscription.SentStart = null);
            }

            bool hasReplayStart = false;
            foreach(LiveSubscription subscription in unsentSubscriptions)
            {
                bool requestSnapshot = subscription.IsMadeWithSnapshot && this.options.ReconnectSnapshot == ReconnectSnapshot.Resend;
                await SendSubscriptionLinesAsync(targetSession, subscription, subscription.SentStart, requestSnapshot, cancellationToken).ConfigureAwait(false);
                subscription.SentOnSession = targetSession;
                hasReplayStart |= subscription.SentStart.HasValue;
            }

            return hasReplayStart;
        }
    }
}
