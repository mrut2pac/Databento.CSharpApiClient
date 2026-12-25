using System;
using System.Collections.Generic;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>What a quote feed subscribed in one go, as one request for each schema: symbols whose contract is not known yet or, after a reconnect, contracts.</summary>
    internal sealed class QuoteSubscription
    {
        public IReadOnlyList<QuoteSymbol> Symbols { get; init; } = Array.Empty<QuoteSymbol>();

        public IReadOnlyList<QuoteContract> Contracts { get; init; } = Array.Empty<QuoteContract>();

        /// <summary>Gets or sets how many of the requests the gateway has not acknowledged yet.</summary>
        public int UnacknowledgedCount { get; set; }

        /// <summary>Gets or sets when the gateway acknowledged the last request.</summary>
        public DateTime AcknowledgedAt { get; set; }
    }
}
