using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.DataModel.Json;
using Databento.CSharpApiClient.JsonSupport;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Reads JSON records the caller already has, such as a downloaded batch file, one line at a time, as <see cref="DatabentoHistoricalJsonClient"/> reads them from a response.
    /// Prices and timestamps are read pretty or not; a record names its symbol only when the data does (a batch job's <c>map_symbols</c>). Compressed data must be decompressed by the caller:
    /// <see cref="System.IO.Compression.GZipStream"/> for gzip, a zstd library of your choice for zstd.
    /// </summary>
    public static class JsonRecordReader
    {
        /// <summary>
        /// Reads the consolidated BBO records (<c>cbbo-1s</c>, <c>cbbo-1m</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<CbboRecordJson> ReadCbboAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Cbbo, (CbboRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadCbboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<CbboRecordJson> ReadCbbo(Stream jsonStream)
        {
            return ReadCbboAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the trade records (<c>trades</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<TradeRecordJson> ReadTradesAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Trades, (TradeRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadTradesAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<TradeRecordJson> ReadTrades(Stream jsonStream)
        {
            return ReadTradesAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the MBP-1 records (<c>mbp-1</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<Mbp1RecordJson> ReadMbp1Async(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Mbp1, (Mbp1RecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadMbp1Async(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<Mbp1RecordJson> ReadMbp1(Stream jsonStream)
        {
            return ReadMbp1Async(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the MBO records (<c>mbo</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<MboRecordJson> ReadMboAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Mbo, (MboRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadMboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<MboRecordJson> ReadMbo(Stream jsonStream)
        {
            return ReadMboAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the MBP-10 records (<c>mbp-10</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<Mbp10RecordJson> ReadMbp10Async(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Mbp10, (Mbp10RecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadMbp10Async(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<Mbp10RecordJson> ReadMbp10(Stream jsonStream)
        {
            return ReadMbp10Async(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the TBBO records (<c>tbbo</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<TbboRecordJson> ReadTbboAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Tbbo, (TbboRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadTbboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<TbboRecordJson> ReadTbbo(Stream jsonStream)
        {
            return ReadTbboAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the BBO records (<c>bbo-1s</c>, <c>bbo-1m</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<BboRecordJson> ReadBboAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Bbo, (BboRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadBboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<BboRecordJson> ReadBbo(Stream jsonStream)
        {
            return ReadBboAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the TCBBO records (<c>tcbbo</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<TcbboRecordJson> ReadTcbboAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Tcbbo, (TcbboRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadTcbboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<TcbboRecordJson> ReadTcbbo(Stream jsonStream)
        {
            return ReadTcbboAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the CMBP-1 records (<c>cmbp-1</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<Cmbp1RecordJson> ReadCmbp1Async(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Cmbp1, (Cmbp1RecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadCmbp1Async(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<Cmbp1RecordJson> ReadCmbp1(Stream jsonStream)
        {
            return ReadCmbp1Async(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the OHLCV bars of any interval (<c>ohlcv-1s</c>, <c>-1m</c>, <c>-1h</c>, <c>-1d</c>, <c>-eod</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<OhlcvRecordJson> ReadOhlcvAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Ohlcv, (OhlcvRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadOhlcvAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<OhlcvRecordJson> ReadOhlcv(Stream jsonStream)
        {
            return ReadOhlcvAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the statistics records (<c>statistics</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<StatisticsRecordJson> ReadStatisticsAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Statistics, (StatisticsRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadStatisticsAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<StatisticsRecordJson> ReadStatistics(Stream jsonStream)
        {
            return ReadStatisticsAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the instrument definition records (<c>definition</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<DefinitionRecordJson> ReadDefinitionsAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Definitions, (DefinitionRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadDefinitionsAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<DefinitionRecordJson> ReadDefinitions(Stream jsonStream)
        {
            return ReadDefinitionsAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the status records (<c>status</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<StatusRecordJson> ReadStatusAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Status, (StatusRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadStatusAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<StatusRecordJson> ReadStatus(Stream jsonStream)
        {
            return ReadStatusAsync(jsonStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the imbalance records (<c>imbalance</c>) of JSON data as they are read.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">A line is not a JSON record, or holds a record of another schema.</exception>
        public static IAsyncEnumerable<ImbalanceRecordJson> ReadImbalanceAsync(Stream jsonStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(jsonStream);
            return ReadAsync(jsonStream, DbnRecordLayouts.Imbalance, (ImbalanceRecordJson record) => record.Header, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadImbalanceAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="jsonStream">JSON data, one record per line, positioned at its start; left open.</param>
        /// <exception cref="ArgumentNullException"><paramref name="jsonStream"/> is <see langword="null"/>.</exception>
        public static IEnumerable<ImbalanceRecordJson> ReadImbalance(Stream jsonStream)
        {
            return ReadImbalanceAsync(jsonStream).ToBlockingEnumerable();
        }

        // the records of one schema, read as the JSON client reads a response: a record of another schema's record type fails, as
        // in DbnReader, and so does a line that isn't a JSON record
        private static async IAsyncEnumerable<TJson> ReadAsync<TJson, TDbn>(
            Stream jsonStream,
            DbnRecordLayout<TDbn> layout,
            Func<TJson, RecordHeaderJson> getHeader,
            [EnumeratorCancellation] CancellationToken cancellationToken)
            where TJson : class
        {
            await foreach(TJson record in JsonRecordLines.ReadAsync(jsonStream, getHeader, requireHeader: true, MalformedLine, cancellationToken).ConfigureAwait(false))
            {
                RType recordType = getHeader(record).RecordType;
                if(!layout.Accepts(recordType))
                {
                    throw new InvalidDataException(
                        string.Format(CultureInfo.InvariantCulture, "Unexpected rtype 0x{0:X2} in {1} data.", (byte)recordType, layout.Name));
                }

                yield return record;
            }
        }

        private static Exception MalformedLine(string recordType, long lineNumber, Exception ex)
        {
            return new InvalidDataException(
                string.Format(CultureInfo.InvariantCulture, "Failed to read a {0} record from line {1} of the JSON data: {2}", recordType, lineNumber, ex.Message),
                ex);
        }
    }
}
