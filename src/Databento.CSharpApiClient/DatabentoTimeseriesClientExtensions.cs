// Ignore Spelling: Api Databento Bbo Cbbo Tcbbo Ohlcv Mbo Mbp Tbbo Cmbp

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// The one-symbol and synchronous forms of the <see cref="IDatabentoTimeseriesClient"/> calls. A one-symbol call asks for a list of that one symbol, which both clients send exactly as their own
    /// one-symbol calls; on a client's own type its methods are called instead of these.
    /// </summary>
    public static class DatabentoTimeseriesClientExtensions
    {
        /// <summary>
        /// Gets consolidated BBO 1-second snapshots for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<ICbboRecord[]> GetCbbo1sAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetCbbo1sAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets consolidated BBO 1-second snapshots for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ICbboRecord[] GetCbbo1s(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetCbbo1sAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets consolidated BBO 1-second snapshots for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ICbboRecord[] GetCbbo1s(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetCbbo1sAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets consolidated BBO 1-minute snapshots for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<ICbboRecord[]> GetCbbo1mAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetCbbo1mAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets consolidated BBO 1-minute snapshots for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ICbboRecord[] GetCbbo1m(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetCbbo1mAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets consolidated BBO 1-minute snapshots for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ICbboRecord[] GetCbbo1m(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetCbbo1mAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets BBO 1-second snapshots for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IBboRecord[]> GetBbo1sAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetBbo1sAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets BBO 1-second snapshots for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IBboRecord[] GetBbo1s(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetBbo1sAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets BBO 1-second snapshots for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IBboRecord[] GetBbo1s(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetBbo1sAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets BBO 1-minute snapshots for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IBboRecord[]> GetBbo1mAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetBbo1mAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets BBO 1-minute snapshots for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IBboRecord[] GetBbo1m(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetBbo1mAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets BBO 1-minute snapshots for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IBboRecord[] GetBbo1m(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetBbo1mAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trades, each with the consolidated BBO just before it, for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<ITcbboRecord[]> GetTcbboAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetTcbboAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets trades, each with the consolidated BBO just before it, for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ITcbboRecord[] GetTcbbo(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetTcbboAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trades, each with the consolidated BBO just before it, for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ITcbboRecord[] GetTcbbo(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetTcbboAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trades for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<ITradeRecord[]> GetTradesAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetTradesAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets trades for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ITradeRecord[] GetTrades(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetTradesAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trades for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ITradeRecord[] GetTrades(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetTradesAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets 1-second OHLCV bars for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IOhlcvRecord[]> GetOhlcv1sAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1sAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets 1-second OHLCV bars for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1s(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetOhlcv1sAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets 1-second OHLCV bars for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1s(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1sAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets 1-minute OHLCV bars for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IOhlcvRecord[]> GetOhlcv1mAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1mAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets 1-minute OHLCV bars for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1m(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetOhlcv1mAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets 1-minute OHLCV bars for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1m(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1mAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets 1-hour OHLCV bars for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IOhlcvRecord[]> GetOhlcv1hAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1hAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets 1-hour OHLCV bars for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1h(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetOhlcv1hAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets 1-hour OHLCV bars for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1h(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1hAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets daily OHLCV bars for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IOhlcvRecord[]> GetOhlcv1dAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1dAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets daily OHLCV bars for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1d(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetOhlcv1dAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets daily OHLCV bars for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IOhlcvRecord[] GetOhlcv1d(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetOhlcv1dAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets statistics, such as settlement prices and open interest, for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IStatisticsRecord[]> GetStatisticsAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetStatisticsAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets statistics, such as settlement prices and open interest, for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IStatisticsRecord[] GetStatistics(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetStatisticsAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets statistics, such as settlement prices and open interest, for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IStatisticsRecord[] GetStatistics(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetStatisticsAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets market-by-order events, each order's adds, cancels, modifications, trades and fills, for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IMboRecord[]> GetMboAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetMboAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets market-by-order events, each order's adds, cancels, modifications, trades and fills, for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IMboRecord[] GetMbo(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetMboAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets market-by-order events, each order's adds, cancels, modifications, trades and fills, for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IMboRecord[] GetMbo(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetMboAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets order book events with the venue's best bid and offer after each for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IMbp1Record[]> GetMbp1Async(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetMbp1Async(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets order book events with the venue's best bid and offer after each for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IMbp1Record[] GetMbp1(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetMbp1Async(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets order book events with the venue's best bid and offer after each for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IMbp1Record[] GetMbp1(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetMbp1Async(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets order book events with the venue's top ten price levels after each for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IMbp10Record[]> GetMbp10Async(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetMbp10Async(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets order book events with the venue's top ten price levels after each for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IMbp10Record[] GetMbp10(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetMbp10Async(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets order book events with the venue's top ten price levels after each for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IMbp10Record[] GetMbp10(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetMbp10Async(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trades with the venue's best bid and offer just before each for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<ITbboRecord[]> GetTbboAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetTbboAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets trades with the venue's best bid and offer just before each for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ITbboRecord[] GetTbbo(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetTbboAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trades with the venue's best bid and offer just before each for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ITbboRecord[] GetTbbo(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetTbboAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets order book events with the consolidated best bid and offer after each for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<ICmbp1Record[]> GetCmbp1Async(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetCmbp1Async(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets order book events with the consolidated best bid and offer after each for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ICmbp1Record[] GetCmbp1(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetCmbp1Async(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets order book events with the consolidated best bid and offer after each for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static ICmbp1Record[] GetCmbp1(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetCmbp1Async(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets auction imbalances for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IImbalanceRecord[]> GetImbalanceAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetImbalanceAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets auction imbalances for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IImbalanceRecord[] GetImbalance(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetImbalanceAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets auction imbalances for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IImbalanceRecord[] GetImbalance(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetImbalanceAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trading status changes, such as halts, for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IStatusRecord[]> GetStatusAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetStatusAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets trading status changes, such as halts, for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IStatusRecord[] GetStatus(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetStatusAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets trading status changes, such as halts, for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>XNAS.ITCH</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IStatusRecord[] GetStatus(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetStatusAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets instrument definitions for one symbol.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static Task<IDefinitionRecord[]> GetDefinitionsAsync(
            this IDatabentoTimeseriesClient client,
            string dataset,
            string symbol,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetDefinitionsAsync(dataset, new[] { symbol }, startUtc, endUtc, cancellationToken);
        }

        /// <summary>
        /// Gets instrument definitions for one symbol, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbol">Databento raw symbol.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IDefinitionRecord[] GetDefinitions(this IDatabentoTimeseriesClient client, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            return client.GetDefinitionsAsync(dataset, symbol, startUtc, endUtc).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets instrument definitions for several symbols, synchronously.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="dataset">Databento dataset, e.g. <c>OPRA.PILLAR</c>.</param>
        /// <param name="symbols">Databento raw symbols, or <see cref="DatabentoConstants.AllSymbols"/> alone for every symbol of the dataset.</param>
        /// <param name="startUtc">Start of the range, inclusive.</param>
        /// <param name="endUtc">End of the range, exclusive.</param>
        /// <returns>The range's records: a new array the caller owns, empty when there are none, never null.</returns>
        public static IDefinitionRecord[] GetDefinitions(this IDatabentoTimeseriesClient client, string dataset, IReadOnlyList<string> symbols, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.GetDefinitionsAsync(dataset, symbols, startUtc, endUtc).GetAwaiter().GetResult();
        }
    }
}
