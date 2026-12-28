using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// A live client whose connection drops: what it retries and what it does not, the subscriptions it sends again, and the gap it replays with each record read once. Each connection is a
    /// fake gateway of its own (<see cref="FakeGatewayStream"/>), the clock is the test's and no test waits out a delay; every value is invented.
    /// </summary>
    [TestClass]
    public class DatabentoLiveClientReconnectTests
    {
        private const string Accepted = "success=1|session_id=1766400000";
        private const string StartSession = "start_session";

        /// <summary>
        /// When the test's sessions start and its records happen.
        /// </summary>
        private static readonly DateTimeOffset T0 = LiveStreamBuilder.SessionStart;

        // =====================================================================
        // Options
        // =====================================================================

        [TestMethod]
        public void Options_ReconnectDefaults()
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions();

            Assert.IsFalse(options.AutoReconnect);
            Assert.AreEqual(60, options.MaxReconnectAttempts);
            Assert.AreEqual(TimeSpan.FromSeconds(1), options.ReconnectBaseDelay);
            Assert.AreEqual(TimeSpan.FromSeconds(30), options.MaxReconnectDelay);
            Assert.AreEqual(ReconnectReplay.None, options.ReconnectReplay);
            Assert.AreEqual(ReconnectSnapshot.Resend, options.ReconnectSnapshot);
        }

        [TestMethod]
        public void Constructor_ReconnectOptionsOutOfRange_Throws()
        {
            AssertRefused(options => options.MaxReconnectAttempts = 0);
            AssertRefused(options => options.ReconnectBaseDelay = TimeSpan.FromMilliseconds(999));
            AssertRefused(options => options.MaxReconnectDelay = options.ReconnectBaseDelay - TimeSpan.FromTicks(1));
            AssertRefused(options => options.MaxReconnectDelay = TimeSpan.FromDays(1) + TimeSpan.FromTicks(1));
            AssertRefused(options => options.ReconnectReplay = (ReconnectReplay)2);
            AssertRefused(options => options.ReconnectSnapshot = (ReconnectSnapshot)2);
        }

        // =====================================================================
        // Automatic reconnects
        // =====================================================================

        [TestMethod]
        public async Task GatewayCloses_ReconnectsSubscribesAgainAndReadsOn()
        {
            Harness harness = new Harness(Auto());
            FakeGatewayStream firstGateway = harness.Gateway(endStream: true, Trade(0, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(9, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "NQ.FUT" });
            await harness.Client.StartAsync();

            harness.Now = T0.AddSeconds(5);
            harness.OnDelay = () => harness.Now = T0.AddSeconds(8);
            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.IsTrue(firstGateway.IsDisposed);
            CollectionAssert.AreEqual(firstGateway.Lines.Skip(1).ToList(), secondGateway.Lines.Skip(1).ToList());
            Assert.AreEqual("schema=trades|stype_in=raw_symbol|id=0|symbols=ESH7|snapshot=0|is_last=1", secondGateway.Lines[1]);
            Assert.AreEqual("schema=trades|stype_in=parent|id=1|symbols=NQ.FUT|snapshot=0|is_last=1", secondGateway.Lines[2]);
            Assert.AreEqual(StartSession, secondGateway.Lines[3]);
            LiveReconnectedEventArgs raised = harness.Raised.Single();
            Assert.AreEqual(T0.AddSeconds(5), raised.FailedAt);
            Assert.AreEqual(T0.AddSeconds(8), raised.ResumedAt);
            Assert.AreEqual(1, raised.AttemptCount);
            Assert.IsFalse(raised.IsGapReplayed);
            Assert.IsFalse(raised.IsSnapshotResent);
        }

        [TestMethod]
        public async Task Disconnected_RaisedOnceBeforeTheAttempts()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true, Trade(0, 1));
            harness.Unreachable("refused");
            harness.Gateway(endStream: false, Trade(9, 2));
            List<LiveDisconnectedEventArgs> disconnections = new List<LiveDisconnectedEventArgs>();
            harness.Client.Disconnected += (sender, eventArgs) =>
            {
                Assert.AreEqual(0, harness.Delays.Count);
                disconnections.Add(eventArgs);
            };
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            LiveDisconnectedEventArgs disconnection = disconnections.Single();
            Assert.IsTrue(disconnection.IsReconnecting);
            Assert.AreEqual(T0, disconnection.LastHeardAt);
            Assert.AreEqual(LiveFailureReason.ConnectionClosed, ((DatabentoLiveException)disconnection.Failure).Reason);
            Assert.AreEqual(1, harness.Raised.Count);
        }

        [TestMethod]
        public async Task Disconnected_WithoutAutoReconnect_RaisedBeforeTheThrow()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = Auto().ApiKey });
            harness.Gateway(endStream: true, Trade(0, 1));
            List<LiveDisconnectedEventArgs> disconnections = new List<LiveDisconnectedEventArgs>();
            harness.Client.Disconnected += (sender, eventArgs) => disconnections.Add(eventArgs);
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(2));

            Assert.AreSame(thrown, disconnections.Single().Failure);
            Assert.IsFalse(disconnections.Single().IsReconnecting);
        }

        [TestMethod]
        public async Task Disconnected_NotRaisedForACancelOrADispose()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: false, Trade(0, 1));
            harness.Client.Disconnected += (sender, eventArgs) => Assert.Fail("raised");
            await harness.StartAsync(Schema.Trades);
            using(CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
            {
                await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => harness.ReadAsync(2, cancellation.Token));
            }

            Harness disposed = new Harness(Auto());
            disposed.Gateway(endStream: false, Trade(0, 1));
            disposed.Client.Disconnected += (sender, eventArgs) => Assert.Fail("raised");
            await disposed.StartAsync(Schema.Trades);
            Task<List<IRecord>> reading = disposed.ReadAsync(2);
            disposed.Client.Dispose();
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => reading);
        }

        [TestMethod]
        public async Task HeartbeatTimeout_Reconnects()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: false, Trade(0, 1));
            harness.Gateway(endStream: false, Trade(1, 2));
            harness.Client.SilenceTimeout = TimeSpan.FromMilliseconds(100);
            harness.Client.Reconnected += (sender, eventArgs) => harness.Client.SilenceTimeout = TimeSpan.FromSeconds(30);
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.AreEqual(1, harness.Raised.Count);
        }

        [TestMethod]
        public async Task TbboSession_StaysTbboAfterAReconnect()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: false, LiveStreamBuilder.Raw(RType.Mbp1, 80, 11));
            await harness.StartAsync(Schema.Tbbo);

            List<IRecord> records = await harness.ReadAsync(1);

            Assert.IsInstanceOfType(records[0], typeof(TbboRecordDbn));
        }

        [TestMethod]
        public async Task AttemptsRunOut_ThrowsTheLastFailure()
        {
            DatabentoLiveOptions options = Auto();
            options.MaxReconnectAttempts = 3;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true, Trade(0, 1));
            harness.Unreachable("refused 1");
            harness.Unreachable("refused 2");
            harness.Unreachable("refused 3");
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(2));

            Assert.AreEqual(LiveFailureReason.ConnectionClosed, thrown.Reason);
            StringAssert.Contains(thrown.Message, "refused 3");
            Assert.AreEqual(4, harness.Connections);
            Assert.AreEqual(0, harness.Raised.Count);
        }

        [TestMethod]
        public async Task Attempts_BackOffFromTheBaseDelayToTheMaximum()
        {
            DatabentoLiveOptions options = Auto();
            options.MaxReconnectAttempts = 5;
            options.ReconnectBaseDelay = TimeSpan.FromSeconds(2);
            options.MaxReconnectDelay = TimeSpan.FromSeconds(10);
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true);
            for(int i = 0; i < 4; ++i)
            {
                harness.Unreachable("refused");
            }

            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            await harness.ReadAsync(1);

            double[] least = { 2, 4, 8, 10, 10 };
            Assert.AreEqual(least.Length, harness.Delays.Count);
            for(int i = 0; i < least.Length; ++i)
            {
                double seconds = harness.Delays[i].TotalSeconds;
                Assert.IsTrue(seconds >= least[i] && seconds <= least[i] * 1.25, "Attempt " + (i + 1) + " waited " + seconds + " s.");
            }

            Assert.AreEqual(5, harness.Raised.Single().AttemptCount);
        }

        [TestMethod]
        public async Task SessionsThatDropAtOnce_UseUpTheAttempts()
        {
            DatabentoLiveOptions options = Auto();
            options.MaxReconnectAttempts = 2;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(1));

            Assert.AreEqual(3, harness.Connections);
            CollectionAssert.AreEqual(new[] { 1, 2 }, harness.Raised.Select(eventArgs => eventArgs.AttemptCount).ToList());
        }

        [TestMethod]
        public async Task SessionsThatOnlyGoSilent_UseUpTheAttempts()
        {
            DatabentoLiveOptions options = Auto();
            options.MaxReconnectAttempts = 2;
            options.MaxReconnectDelay = TimeSpan.FromSeconds(1);
            Harness harness = new Harness(options);
            for(int i = 0; i < 4; ++i)
            {
                harness.Gateway(endStream: false);
            }

            // each is closed after longer than the maximum delay, but only since the silence is waited out
            harness.Client.SilenceTimeout = TimeSpan.FromMilliseconds(100);
            harness.Client.Reconnected += (sender, eventArgs) => harness.Now += TimeSpan.FromMilliseconds(1050);
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(1));

            Assert.AreEqual(LiveFailureReason.HeartbeatTimeout, thrown.Reason);
            Assert.AreEqual(3, harness.Connections);
        }

        [TestMethod]
        public async Task DroppedBeforeTheMetadata_IsClosedAndTriedAgainWithTheSameSubscriptions()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1));
            FakeGatewayStream secondGateway = harness.StartedThenDropped();
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(10, 1), Trade(11, 2));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.IsTrue(secondGateway.IsDisposed);
            CollectionAssert.AreEqual(secondGateway.Lines.Skip(1).ToList(), thirdGateway.Lines.Skip(1).ToList());
            Assert.AreEqual(2, harness.Raised.Single().AttemptCount);
        }

        [TestMethod]
        public async Task DisposedDuringAnAttempt_ClosesItsConnection()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            FakeGatewayStream secondGateway = harness.Silent();
            await harness.StartAsync(Schema.Trades);
            harness.OnDelay = () => Task.Delay(50).ContinueWith(_ => harness.Client.Dispose(), TaskScheduler.Default);

            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => harness.ReadAsync(1));

            Assert.IsTrue(secondGateway.IsDisposed);
        }

        [TestMethod]
        public async Task SessionThatHeld_StartsTheAttemptsOver()
        {
            DatabentoLiveOptions options = Auto();
            options.MaxReconnectAttempts = 1;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: false, Trade(1, 1));
            harness.Client.Reconnected += (sender, eventArgs) => harness.Now += TimeSpan.FromSeconds(31);
            await harness.StartAsync(Schema.Trades);

            await harness.ReadAsync(1);

            CollectionAssert.AreEqual(new[] { 1, 1 }, harness.Raised.Select(eventArgs => eventArgs.AttemptCount).ToList());
        }

        [TestMethod]
        [DataRow(LiveErrorCode.AuthFailed)]
        [DataRow(LiveErrorCode.ApiKeyDeactivated)]
        [DataRow(LiveErrorCode.ConnectionLimitExceeded)]
        [DataRow(LiveErrorCode.InvalidSubscription)]
        [DataRow(LiveErrorCode.InternalError)]
        [DataRow(LiveErrorCode.ReplayDataAgedOut)]
        [DataRow(null)]
        public async Task ClosedAfterAnError_IsNotRetried(LiveErrorCode? code)
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "invented error", code, isLast: true));
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(2));

            StringAssert.Contains(thrown.Message, "invented error");
            Assert.AreEqual(1, harness.Connections);
        }

        [TestMethod]
        [DataRow(LiveErrorCode.SymbolResolutionFailed)]
        [DataRow(LiveErrorCode.SkippedRecordsAfterSlowReading)]
        public async Task ClosedAfterAnErrorTheSessionSurvives_Reconnects(LiveErrorCode code)
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "invented error", code));
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            List<IRecord> records = await harness.ReadAsync(2);

            Assert.IsInstanceOfType(records[1], typeof(TradeRecordDbn));
        }

        [TestMethod]
        public async Task DroppedRightAfterASymbolsError_IsRetriedEachTime()
        {
            Harness harness = new Harness(Auto());
            for(int i = 0; i < 3; ++i)
            {
                harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "invented error", LiveErrorCode.SymbolResolutionFailed));
            }

            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1 }, await harness.ReadTradesAsync(4));
        }

        [TestMethod]
        public async Task ClosedLongAfterASymbolThatDidNotResolve_DoesNotBlameIt()
        {
            DatabentoLiveOptions options = Auto();
            options.AutoReconnect = false;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "Failed to resolve symbol: ES.NEW", LiveErrorCode.SymbolResolutionFailed), Trade(0, 1));
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(3));

            Assert.IsFalse(thrown.Message.Contains("ES.NEW", StringComparison.Ordinal), thrown.Message);
        }

        [TestMethod]
        public async Task SecondErrorWithoutACode_ThatTheCloseFollowed_IsNotRetried()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "invented error 1"), Trade(0, 1), LiveStreamBuilder.Error(3, "invented error 2"));
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(4));

            StringAssert.Contains(thrown.Message, "invented error 2");
            Assert.AreEqual(1, harness.Connections);
        }

        [TestMethod]
        public async Task ErrorWithoutACode_ThatRecordsFollowed_IsStillNamedByTheClose()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key" });
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "invented error"), Trade(0, 1));
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(3));

            StringAssert.Contains(thrown.Message, "invented error");
        }

        [TestMethod]
        public async Task ErrorWithoutACode_ThatRecordsFollowed_DoesNotStopALaterReconnect()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "invented error"), Trade(0, 1));
            harness.Gateway(endStream: false, Trade(1, 2));
            await harness.StartAsync(Schema.Trades);

            await harness.ReadAsync(3);

            Assert.AreEqual(1, harness.Raised.Count);
        }

        [TestMethod]
        [DataRow("success=0|error=Authentication failed.", LiveFailureReason.AuthenticationFailed)]
        [DataRow("success=0|error=A live data license is required to access GLBX.MDP3.", LiveFailureReason.LicenseRequired)]
        public async Task LoginRefusedOnReconnecting_ThrowsAtOnce(string reply, LiveFailureReason reason)
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            harness.Refusing(reply);
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(1));

            Assert.AreEqual(reason, thrown.Reason);
            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task GatewayThatAnswersOutOfProtocolOrNotAtAll_IsTriedAgain()
        {
            DatabentoLiveOptions options = Auto();
            options.AuthenticationTimeout = TimeSpan.FromMilliseconds(200);
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true);
            harness.Refusing("invented=1");
            harness.Silent();
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            await harness.ReadAsync(1);

            Assert.AreEqual(3, harness.Raised.Single().AttemptCount);
        }

        [TestMethod]
        public async Task ErrorBeforeTheLogin_IsTriedAgain_WhateverItSays()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            harness.Silent().SendLine("error=The license server is restarting");
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);

            await harness.ReadAsync(1);

            Assert.AreEqual(2, harness.Raised.Single().AttemptCount);
        }

        [TestMethod]
        public async Task HandlerThrows_EndsTheReading_AndTheClientCanBeReadAgain()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: false, Trade(1, 1), Trade(2, 2));
            EventHandler<LiveReconnectedEventArgs> throws = (sender, eventArgs) => throw new NotSupportedException("invented");
            harness.Client.Reconnected += throws;
            await harness.StartAsync(Schema.Trades);

            await Assert.ThrowsExceptionAsync<NotSupportedException>(() => harness.ReadAsync(1));

            CollectionAssert.AreEqual(new uint[] { 1 }, await harness.ReadTradesAsync(1));
        }

        [TestMethod]
        public async Task CanceledWhileWaitingToReconnect_ThrowsCanceled()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            await harness.StartAsync(Schema.Trades);
            using(CancellationTokenSource cancel = new CancellationTokenSource())
            {
                harness.Client.DelayAsync = (delay, cancellationToken) =>
                {
                    cancel.Cancel();
                    return Task.Delay(Timeout.Infinite, cancellationToken);
                };

                await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => harness.ReadAsync(1, cancel.Token));
            }

            Assert.AreEqual(1, harness.Connections);
        }

        [TestMethod]
        public async Task DisposedWhileWaitingToReconnect_ThrowsDisposed()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            await harness.StartAsync(Schema.Trades);
            harness.Client.DelayAsync = (delay, cancellationToken) =>
            {
                harness.Client.Dispose();
                Assert.IsTrue(cancellationToken.IsCancellationRequested);
                return Task.Delay(Timeout.Infinite, cancellationToken);
            };

            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => harness.ReadAsync(1));

            Assert.AreEqual(1, harness.Connections);
        }

        [TestMethod]
        public async Task SubscribeWhileReconnecting_WaitsAndGoesToTheNewSession()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);
            Task subscribing = null;
            harness.OnDelay = () =>
            {
                subscribing = harness.Client.SubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" });
                Assert.IsFalse(subscribing.IsCompleted);
            };

            await harness.ReadAsync(1);
            await subscribing.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.AreEqual(StartSession, secondGateway.Lines[2]);
            Assert.AreEqual("schema=definition|stype_in=raw_symbol|id=1|symbols=ESH7|snapshot=0|is_last=1", secondGateway.Lines[3]);
        }

        [TestMethod]
        public async Task SubscribeFromTheReconnectedHandler_IsSent()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 1));
            harness.Client.Reconnected += (sender, eventArgs) => harness.Client.Subscribe(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.StartAsync(Schema.Trades);

            await harness.ReadAsync(1).WaitAsync(TimeSpan.FromSeconds(5));

            StringAssert.StartsWith(secondGateway.Lines[3], "schema=definition|");
        }

        // =====================================================================
        // Snapshots
        // =====================================================================

        [TestMethod]
        [DataRow(ReconnectSnapshot.Resend, "1", true)]
        [DataRow(ReconnectSnapshot.None, "0", false)]
        public async Task SnapshotSubscription_IsSentAgainAsTheOptionSays(ReconnectSnapshot choice, string snapshot, bool isSnapshotResent)
        {
            DatabentoLiveOptions options = Auto(ReconnectReplay.FromLastRecord);
            options.ReconnectSnapshot = choice;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true, Mbo(0, MessageInfoBits.Snapshot));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Mbo(0, MessageInfoBits.Snapshot));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeWithSnapshotAsync(Schema.Mbo, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();

            // the new snapshot repeats the old one's record, which is read again: the caller rebuilds its book from it
            await harness.ReadAsync(2);

            Assert.AreEqual("schema=mbo|stype_in=raw_symbol|id=0|symbols=ESH7|snapshot=" + snapshot + "|is_last=1", secondGateway.Lines[1]);
            Assert.AreEqual(isSnapshotResent, harness.Raised.Single().IsSnapshotResent);
            Assert.IsFalse(harness.Raised.Single().IsGapReplayed);
        }

        // =====================================================================
        // Replaying the gap
        // =====================================================================

        [TestMethod]
        public async Task Replay_StartsASecondBeforeTheLastRecord_AndGivesEachRecordOnce()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));

            // two trades share the last receive time, and the gateway holds a third with it that never arrived
            harness.Gateway(endStream: true, Trade(10, 1), Trade(11, 2), Trade(11, 3));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(10, 1), Trade(11, 2), Trade(11, 3), Trade(11, 4), Trade(12, 5), Finished(), Trade(13, 6));
            await harness.StartAsync(Schema.Trades);
            harness.Now = T0.AddSeconds(20);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3, 4, 5, 6 }, await harness.ReadTradesAsync(7));

            Assert.AreEqual(T0.AddSeconds(10), StartOf(secondGateway, Schema.Trades));
            Assert.IsTrue(harness.Raised.Single().IsGapReplayed);
        }

        [TestMethod]
        public async Task Replay_FromAGatewayWithOtherReceiveTimes_GivesEachRecordOnce()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));

            // each gateway stamps ts_recv by itself: here the second one received the last trade later than the first did, and the third one received a new trade before that time
            harness.Gateway(endStream: true, Trade(10, 1));
            byte[] laterFirstBytes = LiveStreamBuilder.Trade(11, T0.AddSeconds(10), 1, receivedAfterMilliseconds: 5);
            byte[] laterSecondBytes = LiveStreamBuilder.Trade(11, T0.AddSeconds(11), 2, receivedAfterMilliseconds: 5);
            harness.Gateway(endStream: true, laterFirstBytes, laterSecondBytes);
            harness.Gateway(endStream: false, Trade(10, 1), Trade(11, 2), Trade(11.001, 3));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3 }, await harness.ReadTradesAsync(3));
        }

        [TestMethod]
        public async Task Replay_NewRecordsSharingATime_AreAllDelivered()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: false, Trade(10, 1), Trade(11, 2, 12), Trade(11, 3, 12), Trade(11, 4, 12));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3, 4 }, await harness.ReadTradesAsync(4));
        }

        [TestMethod]
        public async Task Replay_LastRecordBehindAnotherInstruments_StartsFromTheNewest()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(11, 1, 11), Trade(10.9, 2, 12));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(12, 3));
            await harness.StartAsync(Schema.Trades);

            await harness.ReadAsync(3);

            Assert.AreEqual(T0.AddSeconds(10), StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_RecordWithoutAnEventTime_IsDelivered()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            byte[] undefinedTimeBytes = Trade(10, 2);
            undefinedTimeBytes.AsSpan(8, 8).Fill(0xFF);
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: false, Trade(10, 1), undefinedTimeBytes, Trade(11, 3));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3 }, await harness.ReadTradesAsync(3));
        }

        [TestMethod]
        public async Task Replay_AnInstrumentBehindTheOthers_LosesNothing()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1, 11), Trade(11, 2, 12));

            // instrument 11's trade at 10.5 s was on its way when the connection dropped
            harness.Gateway(endStream: false, Trade(10.5, 3, 11), Trade(11, 2, 12), Trade(12, 4, 12));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3, 4 }, await harness.ReadTradesAsync(4));
        }

        [TestMethod]
        public async Task Replay_EachSchemaFromItsOwnLastRecord()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));

            // dropped at 119 s: the bar of 60 s has not arrived, since it comes at 120 s
            harness.Gateway(endStream: true, Bar(0), Trade(119, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(119, 1), Bar(0), Bar(60), Trade(120, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.SubscribeAsync(Schema.Ohlcv1Min, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();
            harness.Now = T0.AddSeconds(125);

            List<IRecord> records = await harness.ReadAsync(4);

            Assert.AreEqual(T0.AddSeconds(118), StartOf(secondGateway, Schema.Trades));
            Assert.AreEqual(T0.AddSeconds(-1), StartOf(secondGateway, Schema.Ohlcv1Min));
            Assert.AreEqual(T0.AddSeconds(60).UtcDateTime, ((OhlcvRecordDbn)records[2]).TsEventUtc);
            Assert.AreEqual(2U, ((TradeRecordDbn)records[3]).Sequence);
        }

        [TestMethod]
        [DataRow(Schema.Bbo1Sec, RType.Bbo1S)]
        [DataRow(Schema.Bbo1Min, RType.Bbo1M)]
        [DataRow(Schema.ConsolidatedBBO1Sec, RType.Cbbo1S)]
        [DataRow(Schema.ConsolidatedBBO1Min, RType.Cbbo1M)]
        public async Task Replay_QuoteBars_StartFromTheirReceiveTime(string schema, RType recordType)
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));

            // a quiet contract: the bar is of 30 s, its last trade hours old
            harness.Gateway(endStream: true, QuoteBar(recordType, 30));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, QuoteBar(recordType, 30), QuoteBar(recordType, 31), Trade(40, 1));
            await harness.StartAsync(schema);
            harness.Now = T0.AddSeconds(40);

            List<IRecord> records = await harness.ReadAsync(3);

            Assert.AreEqual(T0.AddSeconds(29), StartOf(secondGateway, schema));
            CollectionAssert.AreEqual(new[] { recordType, recordType, RType.Mbp0 }, records.Select(record => record.RecordType).ToList());
        }

        [TestMethod]
        [DataRow(Schema.Trades, 20.0)]
        [DataRow(Schema.Ohlcv1Min, 0.0)]
        [DataRow(Schema.Ohlcv1Hour, -1800.0)]
        public async Task Replay_NothingReadYet_StartsFromTheSubscription(string schema, double expectedSeconds)
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Now = T0.AddSeconds(25);
            harness.Gateway(endStream: true);
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(30, 1));
            await harness.StartAsync(schema);
            harness.Now = T0.AddSeconds(600);

            await harness.ReadAsync(1);

            Assert.AreEqual(T0.AddSeconds(expectedSeconds), StartOf(secondGateway, schema));
        }

        [TestMethod]
        public async Task Replay_NothingReadYet_KeepsTheSubscriptionsOwnStart()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true);
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(30, 1));
            await harness.StartAsync(Schema.Trades, T0.AddHours(-2));

            await harness.ReadAsync(1);

            Assert.AreEqual(T0.AddHours(-2), StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_DroppedDuringTheSubscriptionsOwnReplay_StartsItOver()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(-7000, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(-7000, 1), Trade(-6000, 2));
            await harness.StartAsync(Schema.Trades, T0.AddHours(-2));

            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.AreEqual(T0.AddHours(-2), StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_OfTheGatewaysWholeWindow_IsAskedForAgain()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true);
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades, DatabentoLiveClient.ReplayWindowStart);

            await harness.ReadAsync(1);

            Assert.AreEqual(DatabentoLiveClient.ReplayWindowStart, StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_OwnReplayFinished_StartsNoEarlierThanTheSubscription()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(-7000, 1), Finished());
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 2));
            await harness.StartAsync(Schema.Trades, T0.AddHours(-2));

            await harness.ReadAsync(3);

            Assert.AreEqual(T0.AddSeconds(-5), StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_RecordOutOfOrder_IsLeftOutOnlyWhileReplaying()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(11, 1), Trade(10, 2));
            harness.Gateway(endStream: false, Trade(10, 2), Trade(11, 1), Finished(), Trade(10, 3));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3 }, await harness.ReadTradesAsync(4));
        }

        [TestMethod]
        [DataRow(1, false)]
        [DataRow(2, true)]
        public async Task Replay_OfTwoSchemas_FinishesOnceBothHave(int finishedCount, bool isFinished)
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1), Bar(0));
            List<byte[]> records = new List<byte[]> { Trade(10, 1), Bar(0), Trade(20, 2) };
            records.AddRange(Enumerable.Repeat(Finished(), finishedCount));
            harness.Gateway(endStream: true, records.ToArray());
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(20, 2), Trade(21, 3));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" });
            await harness.Client.SubscribeAsync(Schema.Ohlcv1Min, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3 }, await harness.ReadTradesAsync(4 + finishedCount));

            // an unfinished one starts over
            string start = "|start=" + LiveStreamBuilder.Nanoseconds(T0.AddSeconds(isFinished ? 19 : 9)) + "|";
            Assert.AreEqual(2, thirdGateway.Lines.Count(line => line.StartsWith("schema=trades|", StringComparison.Ordinal) && line.Contains(start, StringComparison.Ordinal)));
        }

        [TestMethod]
        public async Task Replay_UnsubscribedBeforeTheStart_IsNotWaitedFor()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(-7000, 1), Finished());
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.UnsubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();

            await harness.ReadAsync(3);

            Assert.AreEqual(T0.AddSeconds(-5), StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_UnsubscribedBeforeTheStart_BesideALiveOnlySubscriptionOfItsSchema_IsNotWaitedFor()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(-7000, 1), Finished());
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.SubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "NQH7" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.UnsubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();

            await harness.ReadAsync(3);

            Assert.AreEqual(T0.AddSeconds(-5), StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_UnsubscribedAfterItFinished_DoesNotFinishAnother()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));

            // the gateway finished the definitions before the unsubscribe reached it, and the trades' replay is cut
            FakeGatewayStream firstGateway = harness.Gateway(endStream: false, Trade(-7000, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(-7000, 1), Trade(-6000, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.StartAsync();
            await harness.ReadAsync(1);
            await harness.Client.UnsubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" });
            firstGateway.Send(Finished());
            firstGateway.End();

            CollectionAssert.AreEqual(new uint[] { 2 }, await harness.ReadTradesAsync(2));

            Assert.AreEqual(T0.AddHours(-2), StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_APublisherBehindAnother_LosesNothing()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            byte[] otherTradeBytes = Trade(10.5, 2);
            otherTradeBytes[2] = 2;
            harness.Gateway(endStream: true, Trade(11, 1));
            harness.Gateway(endStream: false, otherTradeBytes, Trade(11, 1), Trade(12, 3));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3 }, await harness.ReadTradesAsync(3));
        }

        [TestMethod]
        public async Task Replay_TbboOfDbnVersion4_StartsFromItsLastRecord()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, LiveStreamBuilder.Timed(RType.Tbbo, 80, 11, T0.AddSeconds(10), T0.AddSeconds(10)));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, LiveStreamBuilder.Timed(RType.Tbbo, 80, 11, T0.AddSeconds(11), T0.AddSeconds(11)));
            await harness.StartAsync(Schema.Tbbo);

            await harness.ReadAsync(2);

            Assert.AreEqual(T0.AddSeconds(9), StartOf(secondGateway, Schema.Tbbo));
        }

        [TestMethod]
        public async Task Replay_SnapshotBesideAReplayedSubscription_IsDelivered()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Mbo(5, MessageInfoBits.Snapshot), Mbo(10, 0));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Mbo(5, MessageInfoBits.Snapshot), Mbo(10, 0), Mbo(11, 0));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeWithSnapshotAsync(Schema.Mbo, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.SubscribeAsync(Schema.Mbo, SymbolTypes.RawSymbol, new[] { "NQH7" });
            await harness.Client.StartAsync();

            List<IRecord> records = await harness.ReadAsync(4);

            double[] expected = { 5, 10, 5, 11 };
            CollectionAssert.AreEqual(expected, records.Select(record => (record.TsEventUtc.Value - T0.UtcDateTime).TotalSeconds).ToArray());
            Assert.IsFalse(secondGateway.Lines[1].Contains("start=", StringComparison.Ordinal));
            StringAssert.Contains(secondGateway.Lines[2], "|start=");
        }

        [TestMethod]
        public async Task Replay_DroppedDuringAReplay_KeepsItsStart()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1, 11), Trade(10, 2, 12));

            // instrument 11 is ahead of 12 when the replay is cut, so its last record is no start for 12
            harness.Gateway(endStream: true, Trade(10, 1, 11), Trade(10, 2, 12), Trade(20, 3, 11));
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(10, 1, 11), Trade(10, 2, 12), Trade(12, 4, 12), Trade(20, 3, 11), Trade(21, 5, 11));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3, 4, 5 }, await harness.ReadTradesAsync(5));

            Assert.AreEqual(T0.AddSeconds(9), StartOf(thirdGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_DroppedAfterAFinishedReplay_StartsFromTheNewLastRecord()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: true, Trade(10, 1), Trade(20, 2), Finished());
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(20, 2), Trade(21, 3));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2, 3 }, await harness.ReadTradesAsync(4));

            Assert.AreEqual(T0.AddSeconds(19), StartOf(thirdGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_LastRecordOlderThan23Hours_StartsFrom23HoursAgo()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, LiveStreamBuilder.Timed(RType.InstrumentDef, 520, 11, T0, T0, receivedOffset: 16));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Definition);
            harness.Now = T0.AddHours(40);

            await harness.ReadAsync(2);

            Assert.AreEqual(T0.AddHours(17), StartOf(secondGateway, Schema.Definition));
            Assert.IsTrue(harness.Raised.Single().IsGapReplayed);
        }

        [TestMethod]
        public async Task Replay_StillOlderThan23HoursAfterFailedAttempts_IsMovedAgain()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, LiveStreamBuilder.Timed(RType.InstrumentDef, 520, 11, T0, T0, receivedOffset: 16));
            harness.StartedThenDropped();
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Definition);
            harness.Now = T0.AddHours(40);
            harness.OnDelay = () => harness.Now += TimeSpan.FromHours(2);

            await harness.ReadAsync(2);

            // connected until 40 h, so nothing before that was missed
            Assert.AreEqual(T0.AddHours(44 - 23), StartOf(thirdGateway, Schema.Definition));
        }

        [TestMethod]
        public async Task Replay_CutShortWithRecordsMissingFromBefore23Hours_IsNotMoved()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: true, Trade(10, 1));
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: true, Trade(10, 1));
            FakeGatewayStream fourthGateway = harness.Gateway(endStream: false, Trade(10, 1), Trade(20, 2));
            await harness.StartAsync(Schema.Trades);
            Queue<TimeSpan> outages = new Queue<TimeSpan>(new[] { TimeSpan.FromMinutes(1370), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(1) });
            harness.OnDelay = () => harness.Now += outages.Dequeue();

            // the first outage's records are missing still, so the gateway is asked for all of them, and may refuse
            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.AreEqual(T0.AddSeconds(9), StartOf(thirdGateway, Schema.Trades));
            Assert.AreEqual(T0.AddSeconds(9), StartOf(fourthGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_AfterOneWasRefused_MovesAnOldStartAgain()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, LiveStreamBuilder.Timed(RType.InstrumentDef, 520, 11, T0, T0, receivedOffset: 16));
            harness.Gateway(endStream: false, LiveStreamBuilder.Error(3, "refused", LiveErrorCode.InvalidSubscription, isLast: true));

            // its heartbeat is read at 40 h, so the connection was up until then
            harness.Gateway(endStream: true, LiveStreamBuilder.System(3, LiveSystemCode.Heartbeat, "Heartbeat"));
            FakeGatewayStream fourthGateway = harness.Gateway(endStream: false, Trade(1, 1));
            harness.Now = T0.AddHours(10);
            await harness.StartAsync(Schema.Definition);
            harness.Client.Reconnected += (sender, eventArgs) => harness.Now = eventArgs.IsGapReplayed ? harness.Now : T0.AddHours(40);

            await harness.ReadAsync(2);

            // the gap of 10 h was reported lost, so only the one at 40 h is asked for
            Assert.AreEqual(T0.AddHours(17), StartOf(fourthGateway, Schema.Definition));
        }

        [TestMethod]
        public async Task Replay_LiveOnlySubscriptionBesideAReplayedOne_StartsFromWhenItWasMade()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(-3600, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" });
            await harness.Client.StartAsync();

            await harness.ReadAsync(2);

            StringAssert.Contains(secondGateway.Lines[1], "|start=" + LiveStreamBuilder.Nanoseconds(T0.AddHours(-2)) + "|");
            StringAssert.Contains(secondGateway.Lines[2], "|start=" + LiveStreamBuilder.Nanoseconds(T0.AddSeconds(-5)) + "|");
        }

        [TestMethod]
        public async Task ByHand_NewSubscriptionWithAnOlderStart_LeavesTheOthersStartAlone()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: false, Trade(10, 1), Finished(), Trade(100, 2));
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false);
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(3);

            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" }, DatabentoLiveClient.ReplayWindowStart);
            await harness.Client.ResubscribeAsync();

            StringAssert.Contains(thirdGateway.Lines[2], "|start=" + LiveStreamBuilder.Nanoseconds(T0.AddSeconds(99)) + "|");
        }

        [TestMethod]
        public async Task ByHand_LongAfterTheLastRead_SaysTheGapIsLost()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: false, Trade(10, 1));
            harness.Gateway(endStream: false);
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(1);

            // the session stayed open, but nothing was read from it since
            harness.Now = T0.AddHours(30);
            await harness.Client.ReconnectAsync();

            Assert.IsFalse(await harness.Client.ResubscribeAsync());
        }

        [TestMethod]
        public async Task ByHand_WhileAnAutomaticReconnectWaits_ThrowsAtOnce()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);
            Task reconnecting = null;
            Task resubscribing = null;
            harness.OnDelay = () =>
            {
                reconnecting = harness.Client.ReconnectAsync();
                resubscribing = harness.Client.ResubscribeAsync();
                Assert.IsTrue(reconnecting.IsFaulted && resubscribing.IsFaulted);
            };

            await harness.ReadAsync(1);

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => reconnecting);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => resubscribing);
        }

        [TestMethod]
        public async Task Replay_OfTwoOwnStarts_NeitherIsMoved()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true);
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(1, 1));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-23.5));
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" }, T0.AddHours(-1));
            await harness.Client.StartAsync();

            await harness.ReadAsync(1);

            StringAssert.Contains(secondGateway.Lines[1], "|start=" + LiveStreamBuilder.Nanoseconds(T0.AddHours(-23.5)) + "|");
            StringAssert.Contains(secondGateway.Lines[2], "|start=" + LiveStreamBuilder.Nanoseconds(T0.AddHours(-1)) + "|");
        }

        [TestMethod]
        public async Task Replay_OfAnOwnStartOlderThan23Hours_IsNotMoved()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            DateTimeOffset start = T0.AddHours(-23.5);
            harness.Gateway(endStream: true, Trade(-84_000, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(-84_000, 1), Trade(-83_000, 2));
            await harness.StartAsync(Schema.Trades, start);

            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.AreEqual(start, StartOf(secondGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Replay_OutageLongerThan23Hours_IsReportedLost()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(90_000, 2));
            await harness.StartAsync(Schema.Trades);
            harness.OnDelay = () => harness.Now += TimeSpan.FromHours(23) + TimeSpan.FromSeconds(1);

            await harness.ReadAsync(2);

            Assert.IsNull(StartOf(secondGateway, Schema.Trades));
            Assert.IsFalse(harness.Raised.Single().IsGapReplayed);
        }

        [TestMethod]
        [DataRow(LiveErrorCode.InvalidSubscription, "refused")]
        [DataRow(LiveErrorCode.ReplayDataAgedOut, "aged out")]
        public async Task Replay_Refused_ReconnectsWithoutItAndReportsTheGapLost(LiveErrorCode code, string message)
        {
            DatabentoLiveOptions options = Auto(ReconnectReplay.FromLastRecord);
            options.MaxReconnectAttempts = 1;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true, Trade(10, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, LiveStreamBuilder.Error(3, message, code, isLast: true));

            // a new trade at the last one's time: nothing is replayed now, so nothing is left out
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(10, 2));
            await harness.StartAsync(Schema.Trades);

            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.IsTrue(secondGateway.IsDisposed);
            Assert.IsNull(StartOf(thirdGateway, Schema.Trades));
            CollectionAssert.AreEqual(new[] { true, false }, harness.Raised.Select(eventArgs => eventArgs.IsGapReplayed).ToList());
            Assert.AreEqual(harness.Raised[0].FailedAt, harness.Raised[1].FailedAt);
        }

        [TestMethod]
        public async Task Replay_InvalidSubscriptionThatIsNotAboutTheReplay_EndsTheReadingOnTheNextSession()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            byte[] errorBytes = LiveStreamBuilder.Error(3, "invented error", LiveErrorCode.InvalidSubscription, isLast: true);
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: true, errorBytes);
            harness.Gateway(endStream: true, errorBytes);
            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(3));

            StringAssert.Contains(thrown.Message, "invented error");
            Assert.AreEqual(3, harness.Connections);
        }

        [TestMethod]
        public async Task Replay_InvalidSubscriptionAfterItFinished_EndsTheReading()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: true, Trade(10, 1), Finished(), LiveStreamBuilder.Error(3, "invented error", LiveErrorCode.InvalidSubscription, isLast: true));
            await harness.StartAsync(Schema.Trades);

            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(4));

            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task Replay_RefusedAfterAnUnsubscribe_IsRecoveredByTheSessionAfter()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            byte[] errorBytes = LiveStreamBuilder.Error(3, "refused", LiveErrorCode.InvalidSubscription, isLast: true);
            harness.Gateway(endStream: true, Trade(10, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false);
            harness.Gateway(endStream: true, errorBytes);
            harness.Gateway(endStream: false, Trade(20, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" });
            await harness.Client.StartAsync();
            harness.Client.Reconnected += (sender, eventArgs) =>
            {
                if(harness.Connections == 2)
                {
                    harness.Client.Unsubscribe(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" });
                    secondGateway.Send(errorBytes);
                    secondGateway.End();
                }
            };

            // the first error may be about the unsubscribe, so the caller gets it
            List<IRecord> records = await harness.ReadAsync(3);

            Assert.IsInstanceOfType(records[1], typeof(ErrorRecordDbn));
            Assert.AreEqual(2U, ((TradeRecordDbn)records[2]).Sequence);
            Assert.AreEqual(4, harness.Connections);
        }

        [TestMethod]
        public async Task CallersOwnStartRefused_IsDeliveredAndNotRetried()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "refused", LiveErrorCode.InvalidSubscription, isLast: true));
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades, T0.AddHours(-30));

            Assert.IsInstanceOfType((await harness.ReadAsync(1))[0], typeof(ErrorRecordDbn));
            Assert.AreEqual(1, harness.Connections);
        }

        [TestMethod]
        public async Task NoReplay_DropsTheSubscriptionsOwnStart()
        {
            Harness harness = new Harness(Auto());
            harness.Gateway(endStream: true, Trade(0, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(0, 1));
            await harness.StartAsync(Schema.Trades, T0.AddHours(-2));

            // nothing is left out either: without a replay the client keeps no track of what it gave
            CollectionAssert.AreEqual(new uint[] { 1, 1 }, await harness.ReadTradesAsync(2));

            Assert.IsNull(StartOf(secondGateway, Schema.Trades));
        }

        // =====================================================================
        // Reconnecting by hand
        // =====================================================================

        [TestMethod]
        public async Task ByHand_ReconnectResubscribeStart_ReadsOnWithoutDuplicates()
        {
            DatabentoLiveOptions options = Auto(ReconnectReplay.FromLastRecord);
            options.AutoReconnect = false;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true, Trade(10, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(10, 1), Trade(11, 2));
            await harness.StartAsync(Schema.Trades);
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(2));

            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" });
            bool isGapReplayed = await harness.Client.ResubscribeAsync();
            await harness.Client.StartAsync();

            CollectionAssert.AreEqual(new uint[] { 2 }, await harness.ReadTradesAsync(1));
            Assert.IsTrue(isGapReplayed);
            Assert.AreEqual(0, harness.Raised.Count);

            // the subscription made on the new session is not sent a second time
            CollectionAssert.AreEqual(new[] { "schema=definition", "schema=trades", StartSession }, secondGateway.Lines.Skip(1).Select(line => line.Split('|')[0]).ToList());
        }

        [TestMethod]
        public async Task ByHand_ResubscribeTwice_SendsAndReplaysOnce()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: false, Trade(10, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(10, 1), Trade(11, 2));
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(1);

            await harness.Client.ReconnectAsync();
            Assert.IsTrue(await harness.Client.ResubscribeAsync());
            Assert.IsTrue(await harness.Client.ResubscribeAsync());
            await harness.Client.StartAsync();

            CollectionAssert.AreEqual(new uint[] { 2 }, await harness.ReadTradesAsync(1));
            Assert.AreEqual(3, secondGateway.Lines.Count);
        }

        [TestMethod]
        public async Task Reconnect_WhileConnecting_WaitsAndClosesThatConnection()
        {
            FakeGatewayStream firstGateway = new FakeGatewayStream();
            firstGateway.Handshake("Vh8Qk3mZpR7tW2xY9bN4cL6dF1gJ5sA0", Accepted);
            FakeGatewayStream secondGateway = new FakeGatewayStream();
            secondGateway.Handshake("Vh8Qk3mZpR7tW2xY9bN4cL6dF1gJ5sA0", Accepted);
            TaskCompletionSource<Stream> late = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
            int connections = 0;
            using(DatabentoLiveClient client = new DatabentoLiveClient(Auto(), (host, port, cancellationToken) => connections++ == 0 ? late.Task : Task.FromResult<Stream>(secondGateway)))
            {
                Task connecting = client.ConnectAsync(Datasets.GlbxMdp3);
                Task reconnecting = client.ReconnectAsync();
                late.SetResult(firstGateway);
                await connecting.WaitAsync(TimeSpan.FromSeconds(5));
                await reconnecting.WaitAsync(TimeSpan.FromSeconds(5));

                Assert.IsTrue(firstGateway.IsDisposed);
                Assert.IsFalse(secondGateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task ByHand_WithoutReplay_ResubscribeSaysTheGapIsLost()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key" });
            harness.Gateway(endStream: false);
            harness.Gateway(endStream: false);
            await harness.StartAsync(Schema.Trades);

            // an open session may be left for a new one too
            await harness.Client.ReconnectAsync();

            Assert.IsFalse(await harness.Client.ResubscribeAsync());
        }

        [TestMethod]
        public async Task ByHand_ASubscriptionMadeMeanwhile_KeepsItsOwnStart()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: false);
            harness.Gateway(endStream: true, Trade(-7000, 1));
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(-7000, 1), Trade(-6000, 2));
            await harness.StartAsync(Schema.Definition);
            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(-2));
            await harness.Client.ResubscribeAsync();
            await harness.Client.StartAsync();

            // the next drop, before that replay finished, starts it over
            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.AreEqual(T0.AddHours(-2), StartOf(thirdGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task ByHand_ASubscriptionMadeMeanwhile_KeepsItsOwnStart_WhenTheGapIsLost()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Client.DelayAsync = (delay, cancellationToken) => throw new OperationCanceledException();
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: true, Trade(80_000, 1));
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: false, Trade(80_000, 1), Trade(80_001, 2));
            await harness.StartAsync(Schema.Definition);
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => harness.ReadAsync(1));
            harness.Client.DelayAsync = (delay, cancellationToken) => Task.CompletedTask;
            harness.Now = T0.AddHours(24);
            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddHours(22));
            Assert.IsFalse(await harness.Client.ResubscribeAsync());
            await harness.Client.StartAsync();

            CollectionAssert.AreEqual(new uint[] { 1, 2 }, await harness.ReadTradesAsync(2));

            Assert.AreEqual(T0.AddHours(22), StartOf(thirdGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task ByHand_AfterTheAttemptsRanOut_StartsThemOver()
        {
            DatabentoLiveOptions options = Auto();
            options.MaxReconnectAttempts = 1;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true);
            harness.Unreachable("refused");
            harness.Gateway(endStream: true);
            harness.Gateway(endStream: false, Trade(1, 1));
            await harness.StartAsync(Schema.Trades);
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(1));

            await harness.Client.ReconnectAsync();
            await harness.Client.ResubscribeAsync();
            await harness.Client.StartAsync();

            await harness.ReadAsync(1);
            Assert.AreEqual(1, harness.Raised.Single().AttemptCount);
        }

        [TestMethod]
        public async Task ByHand_WithAutoReconnect_ARefusedReplayIsRecovered_AfterAtLeastASecond()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            harness.Gateway(endStream: false, Trade(10, 1));
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "refused", LiveErrorCode.InvalidSubscription, isLast: true));
            harness.Gateway(endStream: false, Trade(20, 2));
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(1);
            await harness.Client.ReconnectAsync();
            await harness.Client.ResubscribeAsync();
            await harness.Client.StartAsync();

            CollectionAssert.AreEqual(new uint[] { 2 }, await harness.ReadTradesAsync(1));

            Assert.IsTrue(harness.Delays.Single() >= TimeSpan.FromSeconds(1), "Waited " + harness.Delays.Single());
            Assert.AreEqual(1, harness.Raised.Single().AttemptCount);
        }

        [TestMethod]
        public async Task ByHand_FailedAttemptsBetween_DoNotShortenTheOutage()
        {
            DatabentoLiveOptions options = Auto(ReconnectReplay.FromLastRecord);
            options.AutoReconnect = false;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true);
            harness.Unreachable("refused");
            harness.Gateway(endStream: false);
            await harness.StartAsync(Schema.Trades);
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(1));
            harness.Now = T0.AddHours(22);
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Client.ReconnectAsync());

            harness.Now = T0.AddHours(24);
            await harness.Client.ReconnectAsync();

            Assert.IsFalse(await harness.Client.ResubscribeAsync());
        }

        [TestMethod]
        public async Task ByHand_ReplayRefused_IsDelivered_AndTheNextResubscribeAsksForNone()
        {
            DatabentoLiveOptions options = Auto(ReconnectReplay.FromLastRecord);
            options.AutoReconnect = false;
            Harness harness = new Harness(options);
            harness.Gateway(endStream: true, Trade(10, 1));
            harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "refused", LiveErrorCode.InvalidSubscription, isLast: true));
            FakeGatewayStream thirdGateway = harness.Gateway(endStream: true, Trade(20, 2));
            FakeGatewayStream fourthGateway = harness.Gateway(endStream: false, Trade(20, 2), Trade(21, 3));
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(1);

            harness.Client.Reconnect();
            Assert.IsTrue(harness.Client.Resubscribe());
            harness.Client.Start();
            Assert.IsInstanceOfType((await harness.ReadAsync(1))[0], typeof(ErrorRecordDbn));

            harness.Client.Reconnect();
            Assert.IsFalse(harness.Client.Resubscribe());
            harness.Client.Start();
            CollectionAssert.AreEqual(new uint[] { 2 }, await harness.ReadTradesAsync(1));
            Assert.IsNull(StartOf(thirdGateway, Schema.Trades));

            // the drop after it replays as usual
            harness.Client.Reconnect();
            Assert.IsTrue(harness.Client.Resubscribe());
            harness.Client.Start();
            CollectionAssert.AreEqual(new uint[] { 3 }, await harness.ReadTradesAsync(1));
            Assert.AreEqual(T0.AddSeconds(19), StartOf(fourthGateway, Schema.Trades));
        }

        [TestMethod]
        public async Task Reconnect_AfterAFailedConnect_Connects()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key" });
            harness.Unreachable("refused");
            harness.Gateway(endStream: false, Trade(0, 1));
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Client.ConnectAsync(Datasets.GlbxMdp3));

            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();

            await harness.ReadAsync(1);
        }

        [TestMethod]
        public async Task Reconnect_BeforeConnectOrWhileReading_Throws()
        {
            Harness harness = new Harness(Auto());
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Client.ReconnectAsync());
            FakeGatewayStream firstGateway = harness.Gateway(endStream: false, Trade(0, 1));
            await harness.StartAsync(Schema.Trades);
            await using(IAsyncEnumerator<IRecord> recordEnumerator = harness.Client.ReadAllAsync().GetAsyncEnumerator())
            {
                await recordEnumerator.MoveNextAsync();

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Client.ReconnectAsync());
            }

            Assert.IsFalse(firstGateway.IsDisposed);
        }

        [TestMethod]
        public async Task Resubscribe_AfterStart_Throws()
        {
            Harness harness = new Harness(Auto());
            FakeGatewayStream firstGateway = harness.Gateway(endStream: false);
            await harness.StartAsync(Schema.Trades);

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Client.ResubscribeAsync());

            Assert.AreEqual(3, firstGateway.Lines.Count);
        }

        // =====================================================================
        // Subscriptions refused before sending
        // =====================================================================

        [TestMethod]
        public async Task Subscribe_ASymbolAgain_ThrowsWithoutSending()
        {
            Harness harness = new Harness(Auto());
            FakeGatewayStream gateway = harness.Gateway(endStream: false);
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" });

            InvalidOperationException thrown = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESM7", "NQH7" }, T0));

            StringAssert.Contains(thrown.Message, "NQH7");
            Assert.AreEqual(2, gateway.Lines.Count);

            // another schema, another symbology, and the symbols of the refused call are free
            await harness.Client.SubscribeAsync(Schema.Definition, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "12345" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.InstrumentId, new[] { "12345" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESM7" });
        }

        [TestMethod]
        public async Task Subscribe_WithAStartAfterStart_ThrowsWithoutSending()
        {
            Harness harness = new Harness(Auto());
            FakeGatewayStream gateway = harness.Gateway(endStream: false);
            await harness.StartAsync(Schema.Trades);

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" }, T0));

            Assert.AreEqual(3, gateway.Lines.Count);
        }

        // =====================================================================
        // Unsubscribed symbols
        // =====================================================================

        [TestMethod]
        public async Task UnsubscribedSymbols_AreNotSentAgain()
        {
            Harness harness = new Harness(Auto());
            FakeGatewayStream firstGateway = harness.Gateway(endStream: false, Trade(0, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(9, 2));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" });
            await harness.Client.SubscribeAsync(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();
            await harness.ReadAsync(1);

            await harness.Client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" });
            await harness.Client.UnsubscribeAsync(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { "ESH7" });
            firstGateway.End();
            await harness.ReadAsync(1);

            CollectionAssert.AreEqual(new[] { "schema=trades|stype_in=raw_symbol|id=0|symbols=ESH7|snapshot=0|is_last=1", StartSession }, secondGateway.Lines.Skip(1).ToArray());
        }

        [TestMethod]
        public async Task Unsubscribe_BeforeResubscribe_SendsOnlyWhatTheNewSessionHas()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key" });
            harness.Gateway(endStream: false);
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false);
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" });
            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "CLH7" });

            await harness.Client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7", "CLH7" });
            await harness.Client.ResubscribeAsync();

            Assert.AreEqual("unsubscribe|schema=trades|stype_in=raw_symbol|symbols=CLH7|is_last=1", secondGateway.Lines[2]);
            Assert.AreEqual("schema=trades|stype_in=raw_symbol|id=0|symbols=ESH7|snapshot=0|is_last=1", secondGateway.Lines[3]);
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Unsubscribe_ContinuousAfterAReconnect_IsKnownByWhatItLastResolvedTo(bool isResubscribed)
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key" });
            harness.Gateway(endStream: false, LiveStreamBuilder.Mapping(3, 11, DbnSType.Continuous, "ES.c.0", "ESH7"));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false);
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.Continuous, new[] { "ES.c.0" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();
            await harness.ReadAsync(1);
            await harness.Client.ReconnectAsync();
            if(isResubscribed)
            {
                await harness.Client.ResubscribeAsync();
            }

            await harness.Client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });

            Assert.AreEqual(0, harness.Client.ActiveSubscriptions.Count, "the raw symbol ends the continuous subscription that resolved to it too");
            Assert.AreEqual(isResubscribed ? 1 : 0, secondGateway.Lines.Count(line => line.StartsWith("unsubscribe|", StringComparison.Ordinal)));
        }

        [TestMethod]
        public async Task EverythingUnsubscribed_ReconnectsWithoutSubscriptions()
        {
            Harness harness = new Harness(Auto(ReconnectReplay.FromLastRecord));
            FakeGatewayStream firstGateway = harness.Gateway(endStream: false, Trade(0, 1));
            FakeGatewayStream secondGateway = harness.Gateway(endStream: false, Trade(9, 2));
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(1);
            await harness.Client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            firstGateway.End();

            await harness.ReadAsync(1);

            Assert.AreEqual(StartSession, secondGateway.Lines[1]);
            Assert.IsFalse(harness.Raised.Single().IsGapReplayed);
        }

        [TestMethod]
        public async Task SymbolSubscribedAgainWithAnOlderStart_ReadsWhatItMissedWhileUnsubscribed()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key", ReconnectReplay = ReconnectReplay.FromLastRecord });
            harness.Gateway(endStream: false, Trade(0, 1), Trade(60, 5), Trade(60, 6, 12));
            harness.Gateway(endStream: false, Trade(30, 3), Trade(60, 5), Trade(61, 7, 12));
            await harness.Client.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" });
            await harness.Client.StartAsync();
            await harness.ReadAsync(3);
            harness.Now = T0.AddSeconds(62);

            await harness.Client.ReconnectAsync();
            await harness.Client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddSeconds(30));
            Assert.IsTrue(await harness.Client.ResubscribeAsync());
            await harness.Client.StartAsync();

            CollectionAssert.AreEqual(new uint[] { 3, 5, 7 }, await harness.ReadTradesAsync(3));
        }

        [TestMethod]
        public async Task ReplayUnfinishedWhenItsLastSymbolIsUnsubscribed_DoesNotFilterTheNextSession()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key", ReconnectReplay = ReconnectReplay.FromLastRecord });
            harness.Gateway(endStream: false, Trade(60, 5));
            harness.Gateway(endStream: false, Trade(61, 6));
            harness.Gateway(endStream: false, Trade(30, 3), Trade(61, 6));
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(1);
            harness.Now = T0.AddSeconds(62);
            await harness.Client.ReconnectAsync();
            await harness.Client.ResubscribeAsync();
            await harness.Client.StartAsync();
            await harness.ReadAsync(1);
            await harness.Client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });

            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, T0.AddSeconds(30));
            await harness.Client.StartAsync();

            CollectionAssert.AreEqual(new uint[] { 3, 6 }, await harness.ReadTradesAsync(2));
        }

        [TestMethod]
        public async Task Unsubscribe_Tbbo_Mbp1CanBeSubscribedAfterAReconnect()
        {
            Harness harness = new Harness(new DatabentoLiveOptions { ApiKey = "databento-fake-key" });
            harness.Gateway(endStream: false);
            harness.Gateway(endStream: false, LiveStreamBuilder.Raw(RType.Mbp1, 80, 11));
            await harness.StartAsync(Schema.Tbbo);
            await harness.Client.UnsubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, new[] { "ESH7" });

            await harness.Client.ReconnectAsync();
            await harness.Client.SubscribeAsync(Schema.Mbp1, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await harness.Client.StartAsync();

            Assert.IsInstanceOfType((await harness.ReadAsync(1))[0], typeof(Mbp1RecordDbn));
        }

        [TestMethod]
        public async Task SymbolTheGatewayFindsMalformed_EndsTheReadingWithItsError_AfterTheMostAttempts()
        {
            DatabentoLiveOptions options = Auto();
            options.MaxReconnectAttempts = 2;
            Harness harness = new Harness(options);
            for(int i = 0; i < 3; ++i)
            {
                harness.Gateway(endStream: true, LiveStreamBuilder.Error(3, "malformed: ES.NEW", LiveErrorCode.SymbolResolutionFailed));
            }

            await harness.StartAsync(Schema.Trades);

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.ReadAsync(4));

            Assert.AreEqual(LiveFailureReason.ConnectionClosed, thrown.Reason);
            StringAssert.Contains(thrown.Message, "ES.NEW");
            Assert.AreEqual(3, harness.Connections);
        }

        [DataTestMethod]
        [DataRow(LiveErrorCode.InvalidSubscription, "No active subscription for trades schema")]
        [DataRow(LiveErrorCode.SymbolResolutionFailed, "Cannot unsubscribe, no active subscription for: ESH7")]
        public async Task UnsubscribeRefusedByTheGateway_DeliversTheErrorAndStillReconnects(LiveErrorCode code, string message)
        {
            Harness harness = new Harness(Auto());
            FakeGatewayStream firstGateway = harness.Gateway(endStream: false, Trade(0, 1));
            harness.Gateway(endStream: false, Trade(9, 3));
            await harness.StartAsync(Schema.Trades);
            await harness.ReadAsync(1);
            await harness.Client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });

            // the connection ends right after the error, as it would after a fatal one
            firstGateway.Send(LiveStreamBuilder.Error(3, message, code));
            firstGateway.End();
            List<IRecord> records = await harness.ReadAsync(2);

            Assert.AreEqual(code, ((ErrorRecordDbn)records[0]).Code);
            Assert.AreEqual(1, harness.Raised.Count);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static DatabentoLiveOptions Auto(ReconnectReplay replay = ReconnectReplay.None)
        {
            return new DatabentoLiveOptions { ApiKey = "databento-fake-key", AutoReconnect = true, ReconnectReplay = replay };
        }

        private static void AssertRefused(Action<DatabentoLiveOptions> changeOptions)
        {
            DatabentoLiveOptions options = Auto();
            changeOptions(options);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveClient(options));
        }

        private static byte[] Trade(double seconds, uint sequence, uint instrumentId = 11)
        {
            return LiveStreamBuilder.Trade(instrumentId, T0.AddSeconds(seconds), sequence);
        }

        private static byte[] Bar(double seconds)
        {
            return LiveStreamBuilder.Timed(RType.Ohlcv1M, 56, 11, T0.AddSeconds(seconds));
        }

        private static byte[] QuoteBar(RType recordType, double seconds)
        {
            byte[] recordBytes = LiveStreamBuilder.Timed(recordType, 80, 11, T0.AddHours(-4), T0.AddSeconds(seconds));
            recordBytes[29] = (byte)'N'; // the last trade's side, which the consolidated record's decoder requires
            return recordBytes;
        }

        private static byte[] Mbo(double seconds, MessageInfoBits flags)
        {
            byte[] recordBytes = LiveStreamBuilder.Timed(RType.Mbo, 56, 11, T0.AddSeconds(seconds), T0.AddSeconds(seconds), receivedOffset: 40);
            recordBytes[36] = (byte)flags;
            return recordBytes;
        }

        /// <summary>
        /// The end of a schema's replay, whose text the client must not depend on.
        /// </summary>
        private static byte[] Finished()
        {
            return LiveStreamBuilder.System(3, LiveSystemCode.ReplayCompleted, "invented");
        }

        /// <summary>
        /// The start the client's subscription to the schema was sent with, or <see langword="null"/> if it had none.
        /// </summary>
        private static DateTimeOffset? StartOf(FakeGatewayStream gateway, string schema)
        {
            string line = gateway.Lines.Single(sent => sent.StartsWith("schema=" + schema + "|", StringComparison.Ordinal));
            string start = line.Split('|').SingleOrDefault(pair => pair.StartsWith("start=", StringComparison.Ordinal));
            return start == null ? null : DateTimeOffset.UnixEpoch.AddTicks(long.Parse(start.Substring("start=".Length), CultureInfo.InvariantCulture) / 100);
        }

        /// <summary>
        /// A client whose connections are the test's fake gateways, one after another, on the test's clock; the waits before attempts are kept and not waited out.
        /// </summary>
        private sealed class Harness
        {
            private readonly Queue<Func<Stream>> connections = new Queue<Func<Stream>>();

            public Harness(DatabentoLiveOptions options)
            {
                this.Client = new DatabentoLiveClient(options, (host, port, cancellationToken) =>
                {
                    ++this.Connections;
                    return Task.FromResult(this.connections.Dequeue()());
                })
                {
                    GetUtcNow = () => this.Now,
                    DelayAsync = (delay, cancellationToken) =>
                    {
                        this.Delays.Add(delay);
                        this.OnDelay?.Invoke();
                        return Task.CompletedTask;
                    },
                };
                this.Client.Reconnected += (sender, eventArgs) => this.Raised.Add(eventArgs);
            }

            public DatabentoLiveClient Client { get; }

            public DateTimeOffset Now { get; set; } = T0;

            public int Connections { get; private set; }

            public List<TimeSpan> Delays { get; } = new List<TimeSpan>();

            public Action OnDelay { get; set; }

            public List<LiveReconnectedEventArgs> Raised { get; } = new List<LiveReconnectedEventArgs>();

            /// <summary>
            /// Adds a connection that authenticates, answers the start with the records, and then ends if <paramref name="endStream"/> is set.
            /// </summary>
            public FakeGatewayStream Gateway(bool endStream, params byte[][] records)
            {
                FakeGatewayStream gateway = this.Refusing(Accepted);
                Action<string> handleLine = gateway.OnLine;
                gateway.OnLine = line =>
                {
                    handleLine(line);
                    if(line == StartSession)
                    {
                        gateway.Send(LiveStreamBuilder.Build(3, records));
                        if(endStream)
                        {
                            gateway.End();
                        }
                    }
                };
                return gateway;
            }

            /// <summary>
            /// Adds a connection whose gateway answers the login with the given reply and nothing more.
            /// </summary>
            public FakeGatewayStream Refusing(string reply)
            {
                FakeGatewayStream gateway = new FakeGatewayStream();
                gateway.Handshake("Vh8Qk3mZpR7tW2xY9bN4cL6dF1gJ5sA0", reply);
                this.connections.Enqueue(() => gateway);
                return gateway;
            }

            /// <summary>
            /// Adds a connection whose gateway sends nothing at all.
            /// </summary>
            public FakeGatewayStream Silent()
            {
                FakeGatewayStream gateway = new FakeGatewayStream();
                this.connections.Enqueue(() => gateway);
                return gateway;
            }

            /// <summary>
            /// Adds a connection that authenticates and ends on the start, before the metadata.
            /// </summary>
            public FakeGatewayStream StartedThenDropped()
            {
                FakeGatewayStream gateway = this.Refusing(Accepted);
                Action<string> handleLine = gateway.OnLine;
                gateway.OnLine = line =>
                {
                    handleLine(line);
                    if(line == StartSession)
                    {
                        gateway.End();
                    }
                };
                return gateway;
            }

            public void Unreachable(string message)
            {
                this.connections.Enqueue(() => throw new IOException(message));
            }

            public async Task StartAsync(string schema, DateTimeOffset? start = null)
            {
                await this.Client.ConnectAsync(Datasets.GlbxMdp3);
                await this.Client.SubscribeAsync(schema, SymbolTypes.RawSymbol, new[] { "ESH7" }, start);
                await this.Client.StartAsync();
            }

            /// <summary>
            /// Reads the given number of records, canceling the read after 5 seconds so a broken test cannot hang.
            /// </summary>
            public async Task<List<IRecord>> ReadAsync(int count, CancellationToken cancellationToken = default)
            {
                List<IRecord> records = new List<IRecord>();
                using(CancellationTokenSource backstop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    backstop.CancelAfter(TimeSpan.FromSeconds(5));
                    await foreach(IRecord record in this.Client.ReadAllAsync(backstop.Token))
                    {
                        records.Add(record);
                        if(records.Count == count)
                        {
                            break;
                        }
                    }
                }

                return records;
            }

            /// <summary>
            /// Reads the given number of records and gives the sequences of the trades among them.
            /// </summary>
            public async Task<List<uint>> ReadTradesAsync(int count)
            {
                return (await this.ReadAsync(count)).OfType<TradeRecordDbn>().Select(trade => trade.Sequence).ToList();
            }
        }
    }
}
