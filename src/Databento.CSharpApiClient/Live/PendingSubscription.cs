using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A subscription sent to the gateway and not fully answered yet: of one symbol, or after a reconnect of all contracts. The gateway answers each request of each name with a mapping record or with
    /// an error, which does not say what it is about. With one subscription at a time, the names without all their mappings once every answer is in are the ones it does not know.
    /// </summary>
    internal sealed class PendingSubscription
    {
        private readonly Dictionary<string, int> remainingMappings;
        private readonly List<string> symbolErrors = new List<string>();
        private readonly long sentAt = Stopwatch.GetTimestamp();
        private int remainingAnswers;

        /// <summary>
        /// Initializes a subscription none of whose answers has come.
        /// </summary>
        /// <param name="names">Symbols, or instrument IDs, as they are sent</param>
        /// <param name="requestCount">Requests sent for each name, one for each schema</param>
        /// <param name="request">The caller's request, or <see langword="null"/> after a reconnect</param>
        public PendingSubscription(IReadOnlyCollection<string> names, int requestCount, QuoteRequest request)
        {
            this.remainingMappings = names.ToDictionary(name => name, name => requestCount, StringComparer.Ordinal);
            this.remainingAnswers = names.Count * requestCount;
            this.Request = request;
        }

        /// <summary>
        /// Gets the caller's request, or <see langword="null"/> after a reconnect.
        /// </summary>
        public QuoteRequest Request { get; }

        /// <summary>
        /// Gets whether nothing more is awaited.
        /// </summary>
        public bool IsAnswered => this.remainingMappings.Count == 0 || this.remainingAnswers <= 0;

        /// <summary>
        /// Gets the names not mapped yet.
        /// </summary>
        public IReadOnlyCollection<string> UnmappedNames => this.remainingMappings.Keys;

        /// <summary>
        /// Gets the texts of the errors over symbols that came, for people to read.
        /// </summary>
        public IReadOnlyList<string> SymbolErrors => this.symbolErrors;

        /// <summary>
        /// Gets how long the subscription has waited for its answers.
        /// </summary>
        public TimeSpan Waited => Stopwatch.GetElapsedTime(this.sentAt);

        /// <summary>
        /// Counts a mapping record, and says whether it was the last of its name, from which on the name's contract is known.
        /// </summary>
        public bool TakeMapping(SymbolMappingRecordDbn mapping)
        {
            if(mapping.STypeInSymbol == null || !this.remainingMappings.TryGetValue(mapping.STypeInSymbol, out int remainingCount))
            {
                return false;
            }

            --this.remainingAnswers;
            if(remainingCount > 1)
            {
                this.remainingMappings[mapping.STypeInSymbol] = remainingCount - 1;
                return false;
            }

            this.remainingMappings.Remove(mapping.STypeInSymbol);
            return true;
        }

        /// <summary>
        /// Counts an error over a symbol, which answers a request, and keeps its text.
        /// </summary>
        public void TakeSymbolError(string message)
        {
            --this.remainingAnswers;
            this.symbolErrors.Add(message);
        }

        /// <summary>
        /// Says that a name was not mapped, with the gateway's own errors, of which any or none may be about it.
        /// </summary>
        public static string ErrorMessage(string name, IReadOnlyList<string> symbolErrors)
        {
            string message = "The gateway did not say which contract " + name + " is.";
            return symbolErrors.Count == 0 ? message : message + " Its errors over symbols meanwhile: " + string.Join("; ", symbolErrors.Distinct(StringComparer.Ordinal));
        }
    }
}
