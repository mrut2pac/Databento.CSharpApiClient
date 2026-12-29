using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A quote feed's main session: a client of its own, and the read of its records, for a reader that waits for other things too.
    /// </summary>
    internal sealed class QuoteFeedSession
    {
        private IAsyncEnumerator<IRecord> recordEnumerator;
        private Task<bool> waitingMove;
        private DateTime lastIntervalEnd;
        private int lastIntervalEndCount;

        /// <summary>
        /// Makes a session of a client that has yet to connect.
        /// </summary>
        public QuoteFeedSession(DatabentoLiveClient client)
        {
            this.Client = client;
        }

        /// <summary>
        /// Gets the client that holds the session.
        /// </summary>
        public DatabentoLiveClient Client { get; }

        /// <summary>
        /// Begins to read, once the session has started, so that whatever fails afterwards is told of by the read.
        /// </summary>
        public void BeginReading()
        {
            this.recordEnumerator = this.Client.ReadAllAsync().GetAsyncEnumerator();
            this.waitingMove = this.recordEnumerator.MoveNextAsync().AsTask();
        }

        /// <summary>
        /// Gives the next record if it has arrived, and throws once the session has failed. If there is none, <see cref="WaitForRecord"/> tells when there is.
        /// </summary>
        public bool TryReadRecord(out IRecord record)
        {
            record = null;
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

        /// <summary>
        /// The wait for the next record, once <see cref="TryReadRecord"/> found none; it fails if the session does.
        /// </summary>
        public Task WaitForRecord()
        {
            return this.waitingMove;
        }

        /// <summary>
        /// Counts an end-of-interval record, and says how many have come for its time. One for an earlier time than the last does not count.
        /// </summary>
        public int CountIntervalEnd(DateTime intervalEnd)
        {
            if(intervalEnd < this.lastIntervalEnd)
            {
                return 0;
            }

            if(intervalEnd > this.lastIntervalEnd)
            {
                this.lastIntervalEnd = intervalEnd;
                this.lastIntervalEndCount = 0;
            }

            return ++this.lastIntervalEndCount;
        }

        /// <summary>
        /// Closes the session, which ends the read.
        /// </summary>
        public void Close()
        {
            this.Client.Dispose();

            if(this.waitingMove != null)
            {
                // no one waits for it any more
                this.waitingMove.ContinueWith(move => _ = move.Exception, TaskScheduler.Default);
            }
            else if(this.recordEnumerator != null)
            {
                // between two reads, so it ends at once
                _ = this.recordEnumerator.DisposeAsync().AsTask();
            }
        }
    }
}
