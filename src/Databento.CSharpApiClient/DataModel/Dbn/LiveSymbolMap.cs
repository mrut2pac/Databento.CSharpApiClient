using System.Collections.Generic;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// The symbol of each instrument in a live session, from the gateway's symbol-mapping records: the contract's raw symbol (the mapping's <c>stype_out_symbol</c>), as the official C++
    /// client's <c>PitSymbolMap</c> keeps it, so a record from an <c>ES.FUT</c> subscription names its own contract, such as <c>ESZ6</c>. The subscription's input symbol stays on the
    /// delivered <see cref="SymbolMappingRecordDbn"/>. A later mapping of an instrument replaces the earlier one, as a replay sends a subscription's mappings again.
    /// </summary>
    internal sealed class LiveSymbolMap
    {
        private readonly Dictionary<uint, string> symbolsByInstrument = new Dictionary<uint, string>();

        /// <summary>
        /// Maps the record's instrument to its raw symbol, replacing any earlier mapping of the instrument.
        /// </summary>
        /// <param name="mapping">Symbol-mapping record from the gateway</param>
        public void Apply(SymbolMappingRecordDbn mapping)
        {
            this.symbolsByInstrument[mapping.InstrumentId] = mapping.STypeOutSymbol;
        }

        /// <summary>
        /// Gets the raw symbol an instrument is mapped to, or <see langword="null"/> if no mapping has named it.
        /// </summary>
        /// <param name="instrumentId">Record's instrument ID</param>
        public string Find(uint instrumentId)
        {
            return this.symbolsByInstrument.TryGetValue(instrumentId, out string symbol) ? symbol : null;
        }
    }
}
