using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// The quotes that wait for a stream's reader, in a queue for each symbol. A full queue drops its own oldest quote, so no symbol displaces another's, and the reader gets the quote that arrived first
    /// of all symbols.
    /// </summary>
    internal sealed class QuoteQueues : IQuoteReceiver
    {
        // guards everything below, which the loop and the reader share
        private readonly object queuesLock = new object();
        private readonly Dictionary<string, Queue<QueuedQuote>> queues = new Dictionary<string, Queue<QueuedQuote>>(StringComparer.Ordinal);
        private readonly int? maxQuotesPerSymbol;
        private long arrivalCount;
        private long droppedCount;
        private Exception failure;
        private TaskCompletionSource waitingReader;

        /// <summary>
        /// Initializes empty queues.
        /// </summary>
        /// <param name="maxQuotesPerSymbol">The most quotes of a symbol that wait, or <see langword="null"/> for no limit</param>
        public QuoteQueues(int? maxQuotesPerSymbol)
        {
            this.maxQuotesPerSymbol = maxQuotesPerSymbol;
        }

        /// <summary>
        /// Gets how many quotes were dropped from full queues.
        /// </summary>
        public long DroppedCount
        {
            get
            {
                lock(this.queuesLock)
                {
                    return this.droppedCount;
                }
            }
        }

        /// <summary>
        /// Takes the quote that arrived first.
        /// </summary>
        /// <param name="quote">The quote, or <see langword="null"/> if none waits</param>
        /// <param name="endFailure">If none waits, why none will come, or <see langword="null"/> if one may</param>
        public bool TryTake(out Quote quote, out Exception endFailure)
        {
            lock(this.queuesLock)
            {
                Queue<QueuedQuote> earliestQueue = null;
                long earliestNumber = long.MaxValue;
                foreach(Queue<QueuedQuote> queue in this.queues.Values)
                {
                    if(queue.TryPeek(out QueuedQuote first) && first.ArrivalNumber < earliestNumber)
                    {
                        earliestNumber = first.ArrivalNumber;
                        earliestQueue = queue;
                    }
                }

                quote = earliestQueue?.Dequeue().Quote;
                endFailure = quote == null ? this.failure : null;
                return quote != null;
            }
        }

        /// <summary>
        /// Waits, for the one reader, until <see cref="TryTake"/> has something new to tell.
        /// </summary>
        public Task WaitAsync()
        {
            lock(this.queuesLock)
            {
                if(this.failure != null)
                {
                    return Task.CompletedTask;
                }

                foreach(Queue<QueuedQuote> queue in this.queues.Values)
                {
                    if(queue.Count > 0)
                    {
                        return Task.CompletedTask;
                    }
                }

                // the reader goes on elsewhere, never within the loop
                this.waitingReader ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                return this.waitingReader.Task;
            }
        }

        /// <inheritdoc/>
        public void Publish(string sentSymbol, Quote quote)
        {
            lock(this.queuesLock)
            {
                if(!this.queues.TryGetValue(sentSymbol, out Queue<QueuedQuote> queue))
                {
                    queue = new Queue<QueuedQuote>();
                    this.queues.Add(sentSymbol, queue);
                }

                if(queue.Count == this.maxQuotesPerSymbol)
                {
                    queue.Dequeue();
                    ++this.droppedCount;
                }

                queue.Enqueue(new QueuedQuote(++this.arrivalCount, quote));
                this.WakeReader();
            }
        }

        /// <inheritdoc/>
        public void Refresh(string sentSymbol, Quote quote)
        {
            // the symbol's next quote has the totals
        }

        /// <inheritdoc/>
        public void Remove(string sentSymbol)
        {
            lock(this.queuesLock)
            {
                this.queues.Remove(sentSymbol);
            }
        }

        /// <inheritdoc/>
        public void Begin()
        {
            lock(this.queuesLock)
            {
                this.failure = null;
            }
        }

        /// <inheritdoc/>
        public void End(Exception failure)
        {
            lock(this.queuesLock)
            {
                this.failure = failure;
                this.WakeReader();
            }
        }

        private void WakeReader()
        {
            this.waitingReader?.TrySetResult();
            this.waitingReader = null;
        }

        private readonly record struct QueuedQuote(long ArrivalNumber, Quote Quote);
    }
}
