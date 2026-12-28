using System;
using System.Text.RegularExpressions;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A symbol of a quote feed.
    /// </summary>
    internal sealed class QuoteSymbol
    {
        /// <summary>
        /// Gets the symbol as the caller gave it.
        /// </summary>
        public string RequestedSymbol { get; init; }

        /// <summary>
        /// Gets the symbol as it is sent to the gateway, whose mapping record names it.
        /// </summary>
        public string SentSymbol { get; init; }

        /// <summary>
        /// Gets the symbology of <see cref="SentSymbol"/>: a contract's own symbol or a continuous one.
        /// </summary>
        public string STypeIn { get; init; }

        /// <summary>
        /// Gets or sets the contract, or <see langword="null"/> until the gateway has said which it is.
        /// </summary>
        public QuoteContract Contract { get; set; }

        /// <summary>
        /// Reads a caller's symbol, and tells a continuous one by its form.
        /// </summary>
        /// <exception cref="ArgumentException">The symbol is not one contract's.</exception>
        public static QuoteSymbol Parse(string symbol)
        {
            DatabentoLiveClient.CheckControlValue(symbol, nameof(symbol));
            if(symbol.Contains(',', StringComparison.Ordinal)
                || string.Equals(symbol, DatabentoConstants.AllSymbols, StringComparison.Ordinal)
                || symbol.EndsWith(DatabentoConstants.FutureParentSuffix, StringComparison.Ordinal)
                || symbol.EndsWith(DatabentoConstants.OptionParentSuffix, StringComparison.Ordinal)
                || symbol.EndsWith(DatabentoConstants.SpotParentSuffix, StringComparison.Ordinal))
            {
                throw new ArgumentException("A quote is of one contract, by its own symbol such as ESH7 or a continuous one such as ES.v.0, and \"" + symbol + "\" is not one.", nameof(symbol));
            }

            Match continuous = Regex.Match(symbol, @"^(?<root>.+)\.(?<rule>[cnv])\.(?<rank>[0-9]+)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            return new QuoteSymbol
            {
                RequestedSymbol = symbol,
                SentSymbol = continuous.Success ? continuous.Groups["root"].Value + "." + continuous.Groups["rule"].Value.ToLowerInvariant() + "." + continuous.Groups["rank"].Value : symbol,
                STypeIn = continuous.Success ? SymbolTypes.Continuous : SymbolTypes.RawSymbol,
            };
        }
    }
}
