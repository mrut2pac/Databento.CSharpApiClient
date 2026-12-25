using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A name a quote feed subscribed, a symbol or on reconnecting a contract's instrument ID, until the gateway's mapping records say which contract it is: one comes for each request.
    /// </summary>
    internal sealed class PendingMapping
    {
        /// <summary>Gets the symbol, or <see langword="null"/> if the name is that of <see cref="Contract"/>.</summary>
        public QuoteSymbol Symbol { get; init; }

        /// <summary>Gets the contract subscribed again on reconnecting, or <see langword="null"/>.</summary>
        public QuoteContract Contract { get; init; }

        /// <summary>Gets or sets how many of the name's requests have no mapping record yet.</summary>
        public int RemainingCount { get; set; }

        /// <summary>
        /// Gets how long the feed's reader has waited for records since the name was sent. The time the caller takes between two quotes does not count: the mapping may have come by then,
        /// unread.
        /// </summary>
        public TimeSpan Waited { get; private set; }

        /// <summary>Gets when the name was sent, as a <see cref="Stopwatch"/> timestamp.</summary>
        private long SentAt { get; } = Stopwatch.GetTimestamp();

        /// <summary>Counts a wait of the reader that ends now, or the part of it since the name was sent.</summary>
        public void AddWait(long waitStart)
        {
            this.Waited += Stopwatch.GetElapsedTime(Math.Max(waitStart, this.SentAt));
        }

        /// <summary>Says that a name was not mapped, with the gateway's own errors, of which any or none may be about it.</summary>
        public static string ErrorMessage(string name, IReadOnlyList<string> symbolErrors)
        {
            string message = "The gateway did not say which contract " + name + " is.";
            return symbolErrors.Count == 0 ? message : message + " Its errors over symbols meanwhile: " + string.Join("; ", symbolErrors.Distinct(StringComparer.Ordinal));
        }
    }
}
