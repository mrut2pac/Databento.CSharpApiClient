// Ignore Spelling: Api Databento Json

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Json;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.JsonSupport;
using Databento.CSharpApiClient.Transport;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoHistoricalJsonClient
    {
        // ================================================================
        // Core HTTP helpers (with retry)
        // ================================================================

        private Task<HttpResponseMessage> GetWithRetryAsync(string path, CancellationToken cancellationToken)
        {
            return HttpRetryExecutor.SendWithRetryAsync(
                this.transport,
                () => new HttpRequestMessage(HttpMethod.Get, path),
                this.options,
                retryEnabled: true,
                cancellationToken);
        }

        // Serves the requests that carry a symbol list: their parameters go in a form body, since a query string holds fewer than 300
        // OPRA symbols of the 2,000 the API takes. They are reads, so they are retried like a GET; every attempt sends a new copy of
        // the form, as a request's content is read when it is sent.
        private Task<HttpResponseMessage> PostWithRetryAsync(string path, IReadOnlyList<KeyValuePair<string, string>> form, CancellationToken cancellationToken)
        {
            return HttpRetryExecutor.SendWithRetryAsync(
                this.transport,
                () => new HttpRequestMessage(HttpMethod.Post, path)
                {
                    Content = new FormUrlEncodedContent(form),
                },
                this.options,
                retryEnabled: true,
                cancellationToken);
        }

        private async Task<string> PostRawJsonAsync(string path, IReadOnlyList<KeyValuePair<string, string>> form, CancellationToken cancellationToken)
        {
            using(HttpResponseMessage response = await this.PostWithRetryAsync(path, form, cancellationToken).ConfigureAwait(false))
            {
                string body = await ReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
                if(!response.IsSuccessStatusCode)
                {
                    throw BuildHttpException((int)response.StatusCode, body);
                }

                return body;
            }
        }

        private async Task<string> GetRawJsonAsync(string path, CancellationToken cancellationToken)
        {
            using(HttpResponseMessage response = await this.GetWithRetryAsync(path, cancellationToken).ConfigureAwait(false))
            {
                string body = await ReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
                if(!response.IsSuccessStatusCode)
                {
                    throw BuildHttpException((int)response.StatusCode, body);
                }

                return body;
            }
        }

        private async Task<T[]> GetJsonArrayAsync<T>(string path, CancellationToken cancellationToken)
        {
            string json = await this.GetRawJsonAsync(path, cancellationToken).ConfigureAwait(false);
            using(JsonDocument document = JsonDocument.Parse(json))
            {
                JsonElement rootElement = document.RootElement;

                if(rootElement.ValueKind == JsonValueKind.Array)
                {
                    return JsonSerializer.Deserialize<T[]>(json, RecordDeserializeOptions);
                }

                // Some endpoints wrap the array in an envelope object; try common keys.
                if(rootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach(string propertyName in new[] { "result", "data", "items" })
                    {
                        JsonElement arrayElement;
                        if(rootElement.TryGetProperty(propertyName, out arrayElement) && arrayElement.ValueKind == JsonValueKind.Array)
                        {
                            return JsonSerializer.Deserialize<T[]>(arrayElement.GetRawText(), RecordDeserializeOptions);
                        }
                    }
                }
            }

            throw new InvalidDataException("Unexpected JSON structure for array endpoint: " + path);
        }

        // Serves batch.submit_job and symbology.resolve, and retries neither: batch.submit_job is NOT idempotent, and
        // retrying it could create duplicate jobs, so retries are disabled here on purpose. symbology.resolve could be
        // retried safely, but goes through here too. Do not route batch.submit_job through the retrying helpers
        // (GetWithRetryAsync, PostWithRetryAsync, PostRawJsonAsync).
        private async Task<string> PostFormAsync(string path, IEnumerable<KeyValuePair<string, string>> form, CancellationToken cancellationToken)
        {
            using(HttpResponseMessage response = await HttpRetryExecutor.SendWithRetryAsync(
                this.transport,
                () => new HttpRequestMessage(HttpMethod.Post, path)
                {
                    Content = new FormUrlEncodedContent(form),
                },
                this.options,
                retryEnabled: false,
                cancellationToken).ConfigureAwait(false))
            {
                string body = await ReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
                if(!response.IsSuccessStatusCode)
                {
                    throw BuildHttpException((int)response.StatusCode, body);
                }

                return body;
            }
        }

        // ================================================================
        // Timeseries helpers
        // ================================================================

        private Task<CbboRecordJson[]> GetCbboAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return this.GetGenericRecordsAsync(dataset, symbols, schema, startUtc, endUtc, DeserializeCbboJson, cancellationToken);
        }

        private Task<OhlcvRecordJson[]> GetOhlcvAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken)
        {
            return this.GetGenericRecordsAsync(dataset, symbols, schema, startUtc, endUtc, DeserializeOhlcvJson, cancellationToken);
        }

        private async Task<T[]> GetGenericRecordsAsync<T>(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            Func<Stream, CancellationToken, IAsyncEnumerable<T>> deserializeRecords,
            CancellationToken cancellationToken)
        {
            List<T> records = new List<T>();
            await foreach(T record in this.StreamGenericRecordsAsync(dataset, symbols, schema, startUtc, endUtc, deserializeRecords, cancellationToken).ConfigureAwait(false))
            {
                records.Add(record);
            }

            return records.ToArray();
        }

        private IAsyncEnumerable<T> StreamGenericRecordsAsync<T>(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            Func<Stream, CancellationToken, IAsyncEnumerable<T>> deserializeRecords,
            CancellationToken cancellationToken)
        {
            // built here, when the method is called, so bad arguments are refused then rather than on the first MoveNextAsync
            List<KeyValuePair<string, string>> form = BuildTimeseriesForm(dataset, schema, symbols, startUtc, endUtc, this.Compression);
            string requestedSymbol = CoversMoreThanOneSymbol(symbols) ? null : symbols[0];
            return this.StreamGenericRecordsCoreAsync(form, requestedSymbol, deserializeRecords, cancellationToken);
        }

        private async IAsyncEnumerable<T> StreamGenericRecordsCoreAsync<T>(
            IReadOnlyList<KeyValuePair<string, string>> form,
            string requestedSymbol,
            Func<Stream, CancellationToken, IAsyncEnumerable<T>> deserializeRecords,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            // only the status is retried, before any of the body is read: once records have been handed out, a retry would repeat them
            using(HttpResponseMessage response = await this.PostWithRetryAsync(TimeseriesGetRange, form, cancellationToken).ConfigureAwait(false))
            {
                if(!response.IsSuccessStatusCode)
                {
                    string errorBody = await ReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
                    throw BuildHttpException((int)response.StatusCode, errorBody);
                }

                // the response is decompressed by its own first bytes, as the DBN decoder does, not by the options, which may have changed since the request was built
                using(Stream contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
                using(Stream jsonStream = await Zstd.DecompressIfFramedAsync(contentStream, cancellationToken).ConfigureAwait(false))
                {
                    await foreach(T record in deserializeRecords(jsonStream, cancellationToken).ConfigureAwait(false))
                    {
                        AssignRequestedSymbol(record, requestedSymbol);
                        yield return record;
                    }
                }
            }
        }

        /// <summary>
        /// Gives a record of a single-symbol request the symbol requested: such a request sends no map_symbols, so the response names none, and every record belongs to that symbol.
        /// </summary>
        private static void AssignRequestedSymbol<T>(T record, string requestedSymbol)
        {
            if(requestedSymbol != null && record is ISymbolRecord named && named.Symbol == null)
            {
                named.Symbol = requestedSymbol;
            }
        }

        // ================================================================
        // Form builders
        // ================================================================

        private const string TimeseriesGetRange = "timeseries.get_range";

        // the JSON client's own default: its responses are gzipped by the transport about as small as zstd makes them
        private DataCompression Compression => this.options.Compression ?? DataCompression.None;

        private static List<KeyValuePair<string, string>> BuildTimeseriesForm(
            string dataset,
            string schema,
            IReadOnlyList<string> symbols,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            DataCompression compression,
            string stypeIn = null)
        {
            if(string.IsNullOrWhiteSpace(dataset)) { throw new ArgumentException("dataset required", nameof(dataset)); }
            if(symbols == null || symbols.Count == 0)
            {
                // An empty list silently meaning "the entire universe" is a costly footgun. Callers who
                // genuinely want every symbol must opt in explicitly with a single "ALL_SYMBOLS" entry.
                throw new ArgumentException("At least one symbol is required. Pass \"ALL_SYMBOLS\" explicitly to request the whole dataset.", nameof(symbols));
            }

            List<KeyValuePair<string, string>> form = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("dataset", dataset),
                new KeyValuePair<string, string>("schema", schema),
                new KeyValuePair<string, string>("symbols", string.Join(",", symbols)),
                new KeyValuePair<string, string>("start", FormatTimestamp(startUtc)),
                new KeyValuePair<string, string>("end", FormatTimestamp(endUtc)),
                new KeyValuePair<string, string>("stype_in", stypeIn ?? SymbolTypes.RawSymbol),
                new KeyValuePair<string, string>("pretty_px", "true"),
                new KeyValuePair<string, string>("pretty_ts", "true"),
                new KeyValuePair<string, string>("encoding", "json"),
                new KeyValuePair<string, string>("compression", compression.ToApiValue(nameof(DatabentoHistoricalOptions.Compression))),
            };

            if(CoversMoreThanOneSymbol(symbols))
            {
                // The response interleaves the requested symbols, so each record has to name its own.
                // It is deliberately not requested for a single symbol: the caller already knows the
                // answer, and the field is repeated on every record rather than sent once per response.
                form.Add(new KeyValuePair<string, string>("map_symbols", "true"));
            }

            return form;
        }

        private static string FormatTimestamp(DateTimeOffset timestamp)
        {
            return timestamp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Tells whether a request can return records of more than one symbol, which is the only case where a record needs to name the symbol it belongs to.
        /// </summary>
        private static bool CoversMoreThanOneSymbol(IReadOnlyList<string> symbols)
        {
            return symbols.Count > 1
                || string.Equals(symbols[0], AllSymbols, StringComparison.OrdinalIgnoreCase);
        }

        private static List<KeyValuePair<string, string>> BuildMetadataCountForm(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc)
        {
            if(string.IsNullOrWhiteSpace(dataset)) { throw new ArgumentException("dataset required", nameof(dataset)); }
            if(string.IsNullOrWhiteSpace(schema)) { throw new ArgumentException("schema required", nameof(schema)); }
            if(symbols == null || symbols.Count == 0)
            {
                throw new ArgumentException("At least one symbol is required. Pass \"ALL_SYMBOLS\" explicitly to request the whole dataset.", nameof(symbols));
            }

            return new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("dataset", dataset),
                new KeyValuePair<string, string>("schema", schema),
                new KeyValuePair<string, string>("symbols", string.Join(",", symbols)),
                new KeyValuePair<string, string>("start", FormatTimestamp(startUtc)),
                new KeyValuePair<string, string>("end", FormatTimestamp(endUtc)),
                new KeyValuePair<string, string>("stype_in", SymbolTypes.RawSymbol),
            };
        }

        // ================================================================
        // JSON-Lines / array deserializers
        // ================================================================

        private static IAsyncEnumerable<CbboRecordJson> DeserializeCbboJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<CbboRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<OhlcvRecordJson> DeserializeOhlcvJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<OhlcvRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<TradeRecordJson> DeserializeTradesJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<TradeRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<Mbp1RecordJson> DeserializeMbp1Json(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<Mbp1RecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<StatisticsRecordJson> DeserializeStatisticsJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<StatisticsRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<DefinitionRecordJson> DeserializeDefinitionsJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<DefinitionRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<MboRecordJson> DeserializeMboJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<MboRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<Mbp10RecordJson> DeserializeMbp10Json(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<Mbp10RecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<BboRecordJson> DeserializeBboJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<BboRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<TbboRecordJson> DeserializeTbboJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<TbboRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<TcbboRecordJson> DeserializeTcbboJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<TcbboRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<Cmbp1RecordJson> DeserializeCmbp1Json(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<Cmbp1RecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<StatusRecordJson> DeserializeStatusJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<StatusRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<ImbalanceRecordJson> DeserializeImbalanceJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<ImbalanceRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        private static IAsyncEnumerable<SymbolMappingRecordJson> DeserializeSymbolMappingJson(Stream jsonStream, CancellationToken cancellationToken)
            => JsonRecordLines.ReadAsync<SymbolMappingRecordJson>(jsonStream, record => record.Header, requireHeader: false, MalformedResponseLine, cancellationToken);

        // a response line that fails to parse is a real error, not "no data", thrown as a DatabentoException
        private static Exception MalformedResponseLine(string recordType, long lineNumber, Exception ex)
        {
            return new DatabentoException(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Failed to deserialize a {0} record from the JSONL response at line {1}: {2}",
                    recordType,
                    lineNumber,
                    ex.Message),
                ex);
        }

        // ================================================================
        // Error helpers
        // ================================================================

        private static DatabentoHttpException BuildHttpException(int statusCode, string body)
        {
            return DatabentoHttpException.Create(statusCode, body);
        }

        private static async Task<string> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            try
            {
                return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
