using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoLiveClient
    {
        /// <summary>
        /// Reads the session's records as the gateway sends them, every subscribed schema's in one stream, with the symbol-mapping, system and error records among them: callers tell them
        /// apart by type, such as <c>record is TradeRecordDbn trade</c>. Heartbeats are left out unless <see cref="DatabentoLiveOptions.DeliverHeartbeats"/> is set. The stream does not end
        /// while the session lives: it ends by the caller stopping, by cancellation, or by the session failing, each of which but stopping closes the session. With
        /// <see cref="DatabentoLiveOptions.AutoReconnect"/> a dropped or silent connection does not end it: it goes on with a new session, after <see cref="Reconnected"/> was raised.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait for the next record, and closes the session.</param>
        /// <exception cref="InvalidOperationException">The session has not started, or is being read already.</exception>
        /// <exception cref="DatabentoLiveException">
        /// Thrown while reading: the gateway went silent (<see cref="LiveFailureReason.HeartbeatTimeout"/>), closed or broke the connection (<see cref="LiveFailureReason.ConnectionClosed"/>,
        /// naming the gateway's last fatal error record, which was read before it), or refused a schema the license does not cover (<see cref="LiveFailureReason.LicenseRequired"/>, whose
        /// error record is not read). With <see cref="DatabentoLiveOptions.AutoReconnect"/>, a failure not worth reconnecting after, or the last attempt's.
        /// </exception>
        /// <exception cref="TimeoutException">Thrown while reading: the last attempt to reconnect took longer than its timeout.</exception>
        /// <exception cref="InvalidDataException">Thrown while reading: a record the client cannot read, such as one of an unknown type.</exception>
        public IAsyncEnumerable<IRecord> ReadAllAsync(CancellationToken cancellationToken = default)
        {
            this.ThrowIfCannotRead();
            return this.ReadRecordsAsync(cancellationToken);
        }

        private async IAsyncEnumerable<IRecord> ReadRecordsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            LiveSession currentSession;
            lock(this.stateLock)
            {
                currentSession = this.ThrowIfCannotRead();
                this.isReading = true;
                currentSession.BeginReading();
            }

            try
            {
                while(true)
                {
                    IRecord record = null;
                    DatabentoLiveException failure = null;
                    try
                    {
                        record = await currentSession.NextRecordAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch(Exception ex) when(ex is DatabentoLiveException || ex is InvalidDataException)
                    {
                        bool isReconnecting = this.options.AutoReconnect && LiveRetryPolicy.IsConnectionLoss(currentSession, ex);
                        currentSession.Close();
                        this.Disconnected?.Invoke(this, new LiveDisconnectedEventArgs(ex, currentSession.LastHeardAt, isReconnecting));
                        if(!isReconnecting)
                        {
                            throw;
                        }

                        failure = (DatabentoLiveException)ex;
                    }

                    bool isReplayRefusal = failure == null && this.IsRefusedReplay(currentSession, record);
                    this.wasReplayRefused |= isReplayRefusal && !this.options.AutoReconnect;
                    if(failure != null || (isReplayRefusal && this.options.AutoReconnect))
                    {
                        currentSession.EndReading();
                        currentSession = await this.ReconnectSessionAsync(currentSession, failure, cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    // only for symbols subscribed by name, so the mappings of a whole dataset are not kept
                    if(record is SymbolMappingRecordDbn mapping && mapping.STypeInSymbol != null && this.symbolMappings.ContainsKey(mapping.STypeInSymbol))
                    {
                        this.symbolMappings[mapping.STypeInSymbol] = mapping;
                    }

                    if(this.replayTracker != null && !this.replayTracker.Accept(record))
                    {
                        continue;
                    }

                    if(record is SystemRecordDbn system && system.IsHeartbeat && !this.options.DeliverHeartbeats)
                    {
                        continue;
                    }

                    yield return record;
                }
            }
            finally
            {
                currentSession.EndReading();
                lock(this.stateLock)
                {
                    this.isReading = false;
                }
            }
        }

        /// <summary>
        /// The session to read, which must be open and started, and not be read already.
        /// </summary>
        private LiveSession ThrowIfCannotRead()
        {
            LiveSession currentSession = this.OpenSession();
            if(!currentSession.IsStarted)
            {
                throw new InvalidOperationException("Start the session before reading its records.");
            }

            if(this.isReading)
            {
                throw new InvalidOperationException("The session's records are being read already; one reader reads them.");
            }

            return currentSession;
        }
    }
}
