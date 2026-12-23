// Ignore Spelling: Api Databento Bbo Cbbo Tcbbo Ohlcv Mbo Mbp Tbbo Cmbp

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// The time-series calls whose records have a record interface (MBO, MBP-1, MBP-10, TBBO, BBO, CBBO, TCBBO, CMBP-1, trades, OHLCV, statistics, definition, status and imbalance),
    /// returning the interfaces. Code written against it takes either client, or another implementation such as a cache, chosen by configuration or replaced by a fake in tests.
    /// <see cref="DatabentoTimeseriesClientExtensions"/> adds the one-symbol and synchronous forms of each call, so an implementation writes only these.
    /// </summary>
    /// <remarks>
    /// <see cref="DatabentoHistoricalJsonClient"/> and <see cref="DatabentoHistoricalClient"/> implement it explicitly; their own methods still return their record classes.
    /// Each call returns a new array the caller owns and may change, so an implementation that keeps records, such as a cache, must not hand out an array it holds.
    /// The interface is disposable because whoever creates an implementation owns it; code that receives one from elsewhere does not dispose it.
    /// A call added in a later version comes with a default implementation that throws <see cref="NotSupportedException"/>, so implementations written against this version keep compiling.
    /// </remarks>
    public interface IDatabentoTimeseriesClient : IDisposable
    {
        /// <summary>
        /// Gets consolidated BBO 1-second snapshots for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<ICbboRecord[]> GetCbbo1sAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets consolidated BBO 1-minute snapshots for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<ICbboRecord[]> GetCbbo1mAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets BBO 1-second snapshots for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<IBboRecord[]> GetBbo1sAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets BBO 1-minute snapshots for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<IBboRecord[]> GetBbo1mAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets trades, each with the consolidated BBO just before it, for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<ITcbboRecord[]> GetTcbboAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets trades for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<ITradeRecord[]> GetTradesAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets 1-second OHLCV bars for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<IOhlcvRecord[]> GetOhlcv1sAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets 1-minute OHLCV bars for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<IOhlcvRecord[]> GetOhlcv1mAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets 1-hour OHLCV bars for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<IOhlcvRecord[]> GetOhlcv1hAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets daily OHLCV bars for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<IOhlcvRecord[]> GetOhlcv1dAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets statistics, such as settlement prices and open interest, for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        Task<IStatisticsRecord[]> GetStatisticsAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets market-by-order events, each order's adds, cancels, modifications, trades and fills, for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<IMboRecord[]> GetMboAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetMboAsync, which IDatabentoTimeseriesClient added after it was written.");
        }

        /// <summary>
        /// Gets order book events with the venue's best bid and offer after each for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<IMbp1Record[]> GetMbp1Async(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetMbp1Async, which IDatabentoTimeseriesClient added after it was written.");
        }

        /// <summary>
        /// Gets order book events with the venue's top ten price levels after each for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<IMbp10Record[]> GetMbp10Async(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetMbp10Async, which IDatabentoTimeseriesClient added after it was written.");
        }

        /// <summary>
        /// Gets trades with the venue's best bid and offer just before each for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<ITbboRecord[]> GetTbboAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetTbboAsync, which IDatabentoTimeseriesClient added after it was written.");
        }

        /// <summary>
        /// Gets order book events with the consolidated best bid and offer after each for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<ICmbp1Record[]> GetCmbp1Async(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetCmbp1Async, which IDatabentoTimeseriesClient added after it was written.");
        }

        /// <summary>
        /// Gets auction imbalances for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<IImbalanceRecord[]> GetImbalanceAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetImbalanceAsync, which IDatabentoTimeseriesClient added after it was written.");
        }

        /// <summary>
        /// Gets trading status changes, such as halts, for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<IStatusRecord[]> GetStatusAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetStatusAsync, which IDatabentoTimeseriesClient added after it was written.");
        }

        /// <summary>
        /// Gets instrument definitions for several symbols.
        /// </summary>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        /// <exception cref="NotSupportedException">The implementation was written before this call was added.</exception>
        Task<IDefinitionRecord[]> GetDefinitionsAsync(string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException(this.GetType().Name + " does not implement GetDefinitionsAsync, which IDatabentoTimeseriesClient added after it was written.");
        }
    }
}
