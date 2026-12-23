// Ignore Spelling: Api

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Transport;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoHistoricalClient
    {
        // =====================================================================================
        // Core fetch: CBBO (shared by cbbo-1s and cbbo-1m)
        // =====================================================================================

        private async Task<CbboRecordDbn[]> GetCbboAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            string schema,
            CancellationToken cancellationToken)
        {
            return await this.GetRecordsAsync(dataset, symbols, schema, startUtc, endUtc, DbnRecordLayouts.Cbbo, cancellationToken).ConfigureAwait(false);
        }

        // =====================================================================================
        // Core fetch: OHLCV (shared by all 5 OHLCV intervals)
        // =====================================================================================

        private async Task<OhlcvRecordDbn[]> GetOhlcvAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            string schema,
            CancellationToken cancellationToken)
        {
            return await this.GetRecordsAsync(dataset, symbols, schema, startUtc, endUtc, DbnRecordLayouts.Ohlcv, cancellationToken).ConfigureAwait(false);
        }

        // =====================================================================================
        // Core fetch: BBO (shared by bbo-1s and bbo-1m)
        // =====================================================================================

        private async Task<BboRecordDbn[]> GetBboAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            string schema,
            CancellationToken cancellationToken)
        {
            return await this.GetRecordsAsync(dataset, symbols, schema, startUtc, endUtc, DbnRecordLayouts.Bbo, cancellationToken).ConfigureAwait(false);
        }

        // =====================================================================================
        // Core fetch: every schema
        // =====================================================================================

        private async Task<TRecord[]> GetRecordsAsync<TRecord>(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            DbnRecordLayout<TRecord> layout,
            CancellationToken cancellationToken)
        {
            ValidateTimeseriesArguments(dataset, symbols, schema);

            List<TRecord> records = new List<TRecord>();
            await foreach(TRecord record in this.StreamRecordsCoreAsync(dataset, symbols, schema, startUtc, endUtc, layout, cancellationToken).ConfigureAwait(false))
            {
                records.Add(record);
            }

            return records.ToArray();
        }

        private IAsyncEnumerable<TRecord> StreamRecordsAsync<TRecord>(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            DbnRecordLayout<TRecord> layout,
            CancellationToken cancellationToken)
        {
            // checked here, when the method is called, rather than on the first MoveNextAsync of the iterator
            ValidateTimeseriesArguments(dataset, symbols, schema);
            return this.StreamRecordsCoreAsync(dataset, symbols, schema, startUtc, endUtc, layout, cancellationToken);
        }

        private async IAsyncEnumerable<TRecord> StreamRecordsCoreAsync<TRecord>(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            DbnRecordLayout<TRecord> layout,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            List<KeyValuePair<string, string>> form = BuildTimeseriesForm(dataset, schema, symbols, startUtc, endUtc, SymbolTypes.RawSymbol, this.options.Compression ?? DataCompression.Zstd);
            using(Stream dbnStream = await this.OpenPostAsync("timeseries.get_range", form, cancellationToken).ConfigureAwait(false))
            {
                await foreach(TRecord record in DbnDecoder.DecodeAsync(dbnStream, layout, cancellationToken).ConfigureAwait(false))
                {
                    yield return record;
                }
            }
        }

        private static void ValidateTimeseriesArguments(string dataset, IReadOnlyList<string> symbols, string schema)
        {
            if(string.IsNullOrWhiteSpace(dataset)) { throw new ArgumentException("dataset required", nameof(dataset)); }
            if(symbols == null || symbols.Count == 0) { throw new ArgumentException("at least one symbol required", nameof(symbols)); }
            if(string.IsNullOrWhiteSpace(schema)) { throw new ArgumentException("schema required", nameof(schema)); }
        }

        // =====================================================================================
        // HTTP transport with retry
        // =====================================================================================

        private async Task<Stream> OpenPostAsync(string path, IReadOnlyList<KeyValuePair<string, string>> form, CancellationToken cancellationToken)
        {
            // the parameters go in a form body, since a query string holds only fewer than 300 OPRA symbols of the 2,000 the API takes;
            // only the status is retried, before any of the body is read: once records have been handed out, a retry would repeat them
            HttpResponseMessage response = await HttpRetryExecutor.SendWithRetryAsync(
                this.transport,
                () => new HttpRequestMessage(HttpMethod.Post, path)
                {
                    Content = new FormUrlEncodedContent(form),
                },
                this.options,
                retryEnabled: true,
                cancellationToken).ConfigureAwait(false);

            try
            {
                if(!response.IsSuccessStatusCode)
                {
                    await ThrowHttpException(response, cancellationToken).ConfigureAwait(false);
                }

                Stream contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                return new HttpResponseOwningStream(contentStream, response);
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }

        private static async Task ThrowHttpException(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            string body = string.Empty;
            try
            {
                body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                body = string.Empty;
            }

            throw DatabentoHttpException.Create((int)response.StatusCode, body);
        }

        // =====================================================================================
        // Form builder
        // =====================================================================================

        private static List<KeyValuePair<string, string>> BuildTimeseriesForm(
            string dataset,
            string schema,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            string stypeIn,
            DataCompression compression)
        {
            return new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("dataset", dataset),
                new KeyValuePair<string, string>("schema", schema),
                new KeyValuePair<string, string>("symbols", string.Join(",", symbols)),
                new KeyValuePair<string, string>("start", startUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("end", endUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("stype_in", stypeIn ?? SymbolTypes.RawSymbol),
                new KeyValuePair<string, string>("encoding", "dbn"),
                new KeyValuePair<string, string>("compression", compression.ToApiValue(nameof(DatabentoHistoricalOptions.Compression))),
            };
        }
    }
}
