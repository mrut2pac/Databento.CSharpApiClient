using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Reads DBN data the caller already has, such as a downloaded batch file, one record at a time; the record types that carry a <c>Symbol</c> get it from the data's own metadata.
    /// Zstandard-compressed data (<c>.dbn.zst</c>, as batch files are by default) is recognized by its frame and decompressed as it is read, so it is passed as it is, like plain DBN.
    /// </summary>
    public static class DbnReader
    {
        /// <summary>
        /// Reads the consolidated BBO records (<c>cbbo-1s</c>, <c>cbbo-1m</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<CbboRecordDbn> ReadCbboAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Cbbo, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadCbboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<CbboRecordDbn> ReadCbbo(Stream dbnStream)
        {
            return ReadCbboAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the trade records (<c>trades</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<TradeRecordDbn> ReadTradesAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Trades, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadTradesAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<TradeRecordDbn> ReadTrades(Stream dbnStream)
        {
            return ReadTradesAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the MBP-1 records (<c>mbp-1</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<Mbp1RecordDbn> ReadMbp1Async(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Mbp1, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadMbp1Async(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<Mbp1RecordDbn> ReadMbp1(Stream dbnStream)
        {
            return ReadMbp1Async(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the MBO records (<c>mbo</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<MboRecordDbn> ReadMboAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Mbo, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadMboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<MboRecordDbn> ReadMbo(Stream dbnStream)
        {
            return ReadMboAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the MBP-10 records (<c>mbp-10</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<Mbp10RecordDbn> ReadMbp10Async(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Mbp10, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadMbp10Async(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<Mbp10RecordDbn> ReadMbp10(Stream dbnStream)
        {
            return ReadMbp10Async(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the TBBO records (<c>tbbo</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<TbboRecordDbn> ReadTbboAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Tbbo, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadTbboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<TbboRecordDbn> ReadTbbo(Stream dbnStream)
        {
            return ReadTbboAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the BBO records (<c>bbo-1s</c>, <c>bbo-1m</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<BboRecordDbn> ReadBboAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Bbo, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadBboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<BboRecordDbn> ReadBbo(Stream dbnStream)
        {
            return ReadBboAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the TCBBO records (<c>tcbbo</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<TcbboRecordDbn> ReadTcbboAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Tcbbo, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadTcbboAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<TcbboRecordDbn> ReadTcbbo(Stream dbnStream)
        {
            return ReadTcbboAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the CMBP-1 records (<c>cmbp-1</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<Cmbp1RecordDbn> ReadCmbp1Async(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Cmbp1, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadCmbp1Async(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<Cmbp1RecordDbn> ReadCmbp1(Stream dbnStream)
        {
            return ReadCmbp1Async(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the OHLCV bars of any interval (<c>ohlcv-1s</c>, <c>-1m</c>, <c>-1h</c>, <c>-1d</c>, <c>-eod</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<OhlcvRecordDbn> ReadOhlcvAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Ohlcv, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadOhlcvAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<OhlcvRecordDbn> ReadOhlcv(Stream dbnStream)
        {
            return ReadOhlcvAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the statistics records (<c>statistics</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<StatisticsRecordDbn> ReadStatisticsAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Statistics, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadStatisticsAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<StatisticsRecordDbn> ReadStatistics(Stream dbnStream)
        {
            return ReadStatisticsAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the instrument definition records (<c>definition</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<DefinitionRecordDbn> ReadDefinitionsAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Definitions, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadDefinitionsAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<DefinitionRecordDbn> ReadDefinitions(Stream dbnStream)
        {
            return ReadDefinitionsAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the status records (<c>status</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<StatusRecordDbn> ReadStatusAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Status, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadStatusAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<StatusRecordDbn> ReadStatus(Stream dbnStream)
        {
            return ReadStatusAsync(dbnStream).ToBlockingEnumerable();
        }

        /// <summary>
        /// Reads the imbalance records (<c>imbalance</c>) of a DBN stream as they are decoded.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        /// <param name="cancellationToken">Token to stop reading.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dbnStream"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidDataException">The data is not DBN, is cut short or malformed, or holds records of another schema.</exception>
        public static IAsyncEnumerable<ImbalanceRecordDbn> ReadImbalanceAsync(Stream dbnStream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(dbnStream);
            return DbnDecoder.DecodeAsync(dbnStream, DbnRecordLayouts.Imbalance, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReadImbalanceAsync(Stream, CancellationToken)"/>.
        /// </summary>
        /// <param name="dbnStream">DBN data, positioned at its start; left open.</param>
        public static IEnumerable<ImbalanceRecordDbn> ReadImbalance(Stream dbnStream)
        {
            return ReadImbalanceAsync(dbnStream).ToBlockingEnumerable();
        }
    }
}
