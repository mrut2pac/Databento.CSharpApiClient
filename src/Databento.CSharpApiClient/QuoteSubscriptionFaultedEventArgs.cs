using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What <see cref="DatabentoLiveQuoteSource.SubscriptionFaulted"/> tells of a symbol.
    /// </summary>
    public sealed class QuoteSubscriptionFaultedEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes the event's data.
        /// </summary>
        /// <param name="requestedSymbol">The symbol, as it was subscribed.</param>
        /// <param name="fault">What went wrong.</param>
        /// <param name="message">The gateway's message, or the failure's.</param>
        /// <param name="failure">The exception behind it, or <see langword="null"/> when the gateway only sent a message.</param>
        public QuoteSubscriptionFaultedEventArgs(string requestedSymbol, QuoteSubscriptionFault fault, string message, Exception failure)
        {
            this.RequestedSymbol = requestedSymbol;
            this.Fault = fault;
            this.Message = message;
            this.Failure = failure;
        }

        /// <summary>
        /// Gets the symbol, as it was subscribed.
        /// </summary>
        public string RequestedSymbol { get; }

        /// <summary>
        /// Gets what went wrong.
        /// </summary>
        public QuoteSubscriptionFault Fault { get; }

        /// <summary>
        /// Gets the gateway's message, or the failure's.
        /// </summary>
        public string Message { get; }

        /// <summary>
        /// Gets the exception behind it, or <see langword="null"/> when the gateway only sent a message.
        /// </summary>
        public Exception Failure { get; }
    }
}
