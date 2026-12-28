using System;
using System.Collections.Generic;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A subscription as the caller made it, kept by the client so a reconnect can send it again: with its own ID, in the order the subscriptions were made.
    /// </summary>
    internal sealed class LiveSubscription
    {
        /// <summary>
        /// Gets the ID the client sends with the subscription, which the gateway's acknowledgement names.
        /// </summary>
        public int Id { get; init; }

        /// <summary>
        /// Gets the schema of the records.
        /// </summary>
        public string Schema { get; init; }

        /// <summary>
        /// Gets the symbology of <see cref="Symbols"/>.
        /// </summary>
        public string STypeIn { get; init; }

        /// <summary>
        /// Gets or sets the symbols, a copy of the caller's list without those unsubscribed since; the list itself never changes.
        /// </summary>
        public IReadOnlyList<string> Symbols { get; set; }

        /// <summary>
        /// Gets the time the caller asked to replay from, or <see langword="null"/> for live records only.
        /// </summary>
        public DateTimeOffset? Start { get; init; }

        /// <summary>
        /// Gets whether the caller asked for a snapshot.
        /// </summary>
        public bool IsMadeWithSnapshot { get; init; }

        /// <summary>
        /// Gets when the caller subscribed, by this machine's clock.
        /// </summary>
        public DateTimeOffset SubscribedAt { get; init; }

        /// <summary>
        /// Gets or sets the start the subscription was last sent with, its own at first and a reconnect's after one.
        /// </summary>
        public DateTimeOffset? SentStart { get; set; }

        /// <summary>
        /// Gets or sets the time from which records may be missing, while they are replayed and the gateway has not said it finished; <see langword="null"/> when none are.
        /// A replay cut short by another drop keeps it, and its start.
        /// </summary>
        public DateTimeOffset? MissingFrom { get; set; }

        /// <summary>
        /// Gets or sets the session the subscription was last sent on, so sending the subscriptions again leaves out those made on the new session.
        /// </summary>
        public LiveSession SentOnSession { get; set; }
    }
}
