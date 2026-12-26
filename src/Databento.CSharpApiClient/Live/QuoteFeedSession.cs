using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A quote feed's main session: a client of its own, and the read of its records, which outlives an enumeration of the feed's quotes so a caller can stop reading and go on.
    /// </summary>
    internal sealed class QuoteFeedSession
    {
        private IAsyncEnumerator<IRecord> recordEnumerator;
        private Task<bool> waitingMove;

        public QuoteFeedSession(DatabentoLiveClient client)
        {
            this.Client = client;
        }

        public DatabentoLiveClient Client { get; }

        /// <summary>Gets the names subscribed whose mapping records have not all come yet, as they were sent.</summary>
        public Dictionary<string, PendingMapping> PendingMappings { get; } = new Dictionary<string, PendingMapping>(StringComparer.Ordinal);

        /// <summary>Gets the texts of the errors over symbols that came while a mapping was awaited: for people to read, since nothing else says which symbol one is about.</summary>
        public List<string> SymbolErrors { get; } = new List<string>();

        /// <summary>Gets or sets what ended the session, kept while the quotes read before it are given.</summary>
        public Exception Failure { get; set; }

        /// <summary>Gives the next record if it has arrived. If not, <see cref="WaitForRecord"/> tells when it has.</summary>
        public bool TryReadRecord(out IRecord record)
        {
            record = null;
            this.recordEnumerator ??= this.Client.ReadAllAsync().GetAsyncEnumerator();
            if(this.waitingMove == null)
            {
                ValueTask<bool> move = this.recordEnumerator.MoveNextAsync();
                if(!move.IsCompleted)
                {
                    this.waitingMove = move.AsTask();
                    return false;
                }

                // it does not end but by throwing
                move.GetAwaiter().GetResult();
            }
            else
            {
                if(!this.waitingMove.IsCompleted)
                {
                    return false;
                }

                Task<bool> completedMove = this.waitingMove;
                this.waitingMove = null;
                completedMove.GetAwaiter().GetResult();
            }

            record = this.recordEnumerator.Current;
            return true;
        }

        /// <summary>The wait for the next record, once <see cref="TryReadRecord"/> found none; it fails if the session does.</summary>
        public Task WaitForRecord()
        {
            return this.waitingMove;
        }

        /// <summary>Closes the session, which ends the read.</summary>
        public void Close()
        {
            this.Client.Dispose();

            // no one waits for it any more
            this.waitingMove?.ContinueWith(move => _ = move.Exception, TaskScheduler.Default);
        }
    }
}
