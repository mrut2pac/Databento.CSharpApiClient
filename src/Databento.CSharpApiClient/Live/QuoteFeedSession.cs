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

        /// <summary>Gets or sets the ID the client gives its next subscription, so an acknowledgment read before the subscribe call returns is known.</summary>
        public int NextSubscriptionId { get; set; }

        /// <summary>Gets the subscriptions with a request not acknowledged yet, by the request's ID.</summary>
        public Dictionary<int, QuoteSubscription> UnacknowledgedRequests { get; } = new Dictionary<int, QuoteSubscription>();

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
