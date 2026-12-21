// Ignore Spelling: Api Databento Bbo Cbbo Tcbbo Ohlcv Mbo Mbp Tbbo Cmbp Json

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Json;

namespace Databento.CSharpApiClient
{
    // each call copies its records into a new array of the record interface, so the caller may store any implementation in it
    public sealed partial class DatabentoHistoricalJsonClient : IDatabentoTimeseriesClient
    {
        async Task<ICbboRecord[]> IDatabentoTimeseriesClient.GetCbbo1sAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<CbboRecordJson, ICbboRecord>(await this.GetCbbo1sAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<ICbboRecord[]> IDatabentoTimeseriesClient.GetCbbo1mAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<CbboRecordJson, ICbboRecord>(await this.GetCbbo1mAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IBboRecord[]> IDatabentoTimeseriesClient.GetBbo1sAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<BboRecordJson, IBboRecord>(await this.GetBbo1sAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IBboRecord[]> IDatabentoTimeseriesClient.GetBbo1mAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<BboRecordJson, IBboRecord>(await this.GetBbo1mAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<ITcbboRecord[]> IDatabentoTimeseriesClient.GetTcbboAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<TcbboRecordJson, ITcbboRecord>(await this.GetTcbboAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<ITradeRecord[]> IDatabentoTimeseriesClient.GetTradesAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<TradeRecordJson, ITradeRecord>(await this.GetTradesAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IOhlcvRecord[]> IDatabentoTimeseriesClient.GetOhlcv1sAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<OhlcvRecordJson, IOhlcvRecord>(await this.GetOhlcv1sAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IOhlcvRecord[]> IDatabentoTimeseriesClient.GetOhlcv1mAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<OhlcvRecordJson, IOhlcvRecord>(await this.GetOhlcv1mAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IOhlcvRecord[]> IDatabentoTimeseriesClient.GetOhlcv1hAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<OhlcvRecordJson, IOhlcvRecord>(await this.GetOhlcv1hAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IOhlcvRecord[]> IDatabentoTimeseriesClient.GetOhlcv1dAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<OhlcvRecordJson, IOhlcvRecord>(await this.GetOhlcv1dAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IStatisticsRecord[]> IDatabentoTimeseriesClient.GetStatisticsAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<StatisticsRecordJson, IStatisticsRecord>(await this.GetStatisticsAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IMboRecord[]> IDatabentoTimeseriesClient.GetMboAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<MboRecordJson, IMboRecord>(await this.GetMboAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IMbp1Record[]> IDatabentoTimeseriesClient.GetMbp1Async(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<Mbp1RecordJson, IMbp1Record>(await this.GetMbp1Async(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IMbp10Record[]> IDatabentoTimeseriesClient.GetMbp10Async(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<Mbp10RecordJson, IMbp10Record>(await this.GetMbp10Async(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<ITbboRecord[]> IDatabentoTimeseriesClient.GetTbboAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<TbboRecordJson, ITbboRecord>(await this.GetTbboAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<ICmbp1Record[]> IDatabentoTimeseriesClient.GetCmbp1Async(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<Cmbp1RecordJson, ICmbp1Record>(await this.GetCmbp1Async(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IImbalanceRecord[]> IDatabentoTimeseriesClient.GetImbalanceAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<ImbalanceRecordJson, IImbalanceRecord>(await this.GetImbalanceAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IStatusRecord[]> IDatabentoTimeseriesClient.GetStatusAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<StatusRecordJson, IStatusRecord>(await this.GetStatusAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }

        async Task<IDefinitionRecord[]> IDatabentoTimeseriesClient.GetDefinitionsAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return Utils.AsInterfaces<DefinitionRecordJson, IDefinitionRecord>(await this.GetDefinitionsAsync(dataset, symbols, startUtc, endUtc, cancellationToken).ConfigureAwait(false));
        }
    }
}
