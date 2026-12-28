using System;
using System.Collections.Generic;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// One of a live client's active subscriptions (<see cref="DatabentoLiveClient.ActiveSubscriptions"/>), as it was when the list was read.
    /// </summary>
    public sealed class LiveSubscriptionInfo
    {
        internal LiveSubscriptionInfo(int id, string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start, bool isMadeWithSnapshot)
        {
            this.Id = id;
            this.Schema = schema;
            this.STypeIn = stypeIn;
            this.Symbols = symbols;
            this.Start = start;
            this.IsMadeWithSnapshot = isMadeWithSnapshot;
        }

        /// <summary>
        /// Gets the subscription's ID, which <see cref="DatabentoLiveClient.SubscribeAsync"/> returned and the gateway's acknowledgement names.
        /// </summary>
        public int Id { get; }

        /// <summary>
        /// Gets the schema of the records, such as <see cref="DataModel.Schema.Trades"/>.
        /// </summary>
        public string Schema { get; }

        /// <summary>
        /// Gets the symbology of <see cref="Symbols"/>, such as <see cref="DataModel.SymbolTypes.RawSymbol"/>.
        /// </summary>
        public string STypeIn { get; }

        /// <summary>
        /// Gets the symbols subscribed to, without those unsubscribed since.
        /// </summary>
        public IReadOnlyList<string> Symbols { get; }

        /// <summary>
        /// Gets the time the caller asked to replay from, or <see langword="null"/> for live records only; a reconnect does not change it.
        /// </summary>
        public DateTimeOffset? Start { get; }

        /// <summary>
        /// Gets whether the subscription was made with a snapshot of the order book.
        /// </summary>
        public bool IsMadeWithSnapshot { get; }
    }
}
