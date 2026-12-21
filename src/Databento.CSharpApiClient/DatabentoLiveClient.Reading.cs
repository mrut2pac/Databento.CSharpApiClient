using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoLiveClient
    {
        /// <summary>
        /// Reads the session's records as the gateway sends them, every subscribed schema's in one stream, with the symbol-mapping, system and error records among them: callers tell them
        /// apart by type, such as <c>record is TradeRecordDbn trade</c>. Heartbeats are left out unless <see cref="DatabentoLiveOptions.DeliverHeartbeats"/> is set. The stream does not end
        /// while the session lives: it ends by the caller stopping, by cancellation, or by the session failing, each of which but stopping closes the session.
        /// </summary>
        /// <param name="ct">Cancels the wait for the next record, and closes the session.</param>
        /// <exception cref="InvalidOperationException">The session has not started, or is being read already.</exception>
        /// <exception cref="DatabentoLiveException">
        /// Thrown while reading: the gateway went silent (<see cref="LiveFailureReason.HeartbeatTimeout"/>), closed or broke the connection (<see cref="LiveFailureReason.ConnectionClosed"/>,
        /// naming the gateway's last fatal error record, which was read before it), or refused a schema the license does not cover (<see cref="LiveFailureReason.LicenseRequired"/>, whose
        /// error record is not read).
        /// </exception>
        /// <exception cref="InvalidDataException">Thrown while reading: a record the client cannot read, such as one of an unknown type.</exception>
        public IAsyncEnumerable<IRecord> ReadAllAsync(CancellationToken ct = default)
        {
            this.ThrowIfCannotRead();
            return this.ReadRecordsAsync(ct);
        }

        private async IAsyncEnumerable<IRecord> ReadRecordsAsync([EnumeratorCancellation] CancellationToken ct)
        {
            lock(this.readingGate)
            {
                this.ThrowIfCannotRead();
                this.reading = true;
            }

            try
            {
                using(CancellationTokenSource readToken = CancellationTokenSource.CreateLinkedTokenSource(ct, this.silence.Token))
                {
                    string lastFatalError = null;
                    while(true)
                    {
                        IRecord record = await this.ReadGuardedAsync(token => this.decoder.NextRecordAsync(token), readToken.Token, ct).ConfigureAwait(false);
                        if(record == null)
                        {
                            this.Close();
                            throw new DatabentoLiveException(
                                LiveFailureReason.ConnectionClosed,
                                lastFatalError == null
                                    ? "The live gateway closed the connection."
                                    : "The live gateway closed the connection after its error: " + lastFatalError);
                        }

                        if(record is ErrorRecordDbn error)
                        {
                            if(IsUnlicensedSchema(error))
                            {
                                this.Close();
                                throw new DatabentoLiveException(LiveFailureReason.LicenseRequired, "The live gateway refused a subscription the license does not cover: " + error.Message);
                            }

                            if(error.Code != LiveErrorCode.SymbolResolutionFailed && error.Code != LiveErrorCode.SkippedRecordsAfterSlowReading)
                            {
                                lastFatalError = error.Message;
                            }
                        }
                        else if(record is SystemRecordDbn system && system.IsHeartbeat && !this.options.DeliverHeartbeats)
                        {
                            continue;
                        }

                        yield return record;
                    }
                }
            }
            finally
            {
                // a Close on another thread left the decoder to this enumeration, whose reads are over now
                bool disposeDecoder;
                lock(this.readingGate)
                {
                    this.reading = false;
                    disposeDecoder = this.closed;
                }

                if(disposeDecoder)
                {
                    this.decoder.Dispose();
                }
            }
        }

        private void ThrowIfCannotRead()
        {
            this.ThrowIfNotOpen();
            if(this.decoder == null)
            {
                throw new InvalidOperationException("Start the session before reading its records.");
            }

            if(this.reading)
            {
                throw new InvalidOperationException("The session's records are being read already; one reader reads them.");
            }
        }

        /// <summary>
        /// Whether an error record is the gateway's refusal of a schema the license does not cover, which it tells only by its text, with the code unset, as
        /// <c>Not authorized for mbo schema</c>.
        /// </summary>
        private static bool IsUnlicensedSchema(ErrorRecordDbn error)
        {
            return error.Code == null && error.Message != null && error.Message.StartsWith("Not authorized for", StringComparison.OrdinalIgnoreCase);
        }
    }
}
