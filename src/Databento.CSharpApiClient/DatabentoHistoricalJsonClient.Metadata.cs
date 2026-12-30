// Ignore Spelling: Api Databento Json

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Metadata;
using Databento.CSharpApiClient.DataModel.Symbology;
using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoHistoricalJsonClient
    {
        // ================================================================
        // Metadata
        // ================================================================

        /// <summary>
        /// Returns all dataset identifiers available to the authenticated account.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        public Task<string[]> ListDatasetsAsync(CancellationToken cancellationToken = default)
            => this.GetJsonArrayAsync<string>("metadata.list_datasets", cancellationToken);

        /// <summary>
        /// Returns all dataset identifiers available to the authenticated account.
        /// </summary>
        public string[] ListDatasets() => this.ListDatasetsAsync().GetAwaiter().GetResult();

        /// <summary>
        /// Returns the schema identifiers supported by <paramref name="dataset"/>.
        /// </summary>
        /// <param name="dataset">The dataset identifier (e.g. <c>"XNAS.ITCH"</c>).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public Task<string[]> ListSchemasAsync(string dataset, CancellationToken cancellationToken = default)
            => this.GetJsonArrayAsync<string>("metadata.list_schemas?dataset=" + Uri.EscapeDataString(dataset), cancellationToken);

        /// <summary>
        /// Returns the schema identifiers supported by <paramref name="dataset"/>.
        /// </summary>
        /// <param name="dataset">The dataset identifier (e.g. <c>"XNAS.ITCH"</c>).</param>
        public string[] ListSchemas(string dataset) => this.ListSchemasAsync(dataset).GetAwaiter().GetResult();

        /// <summary>
        /// Returns metadata for all publishers available in the Databento network.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        public Task<PublisherInfo[]> ListPublishersAsync(CancellationToken cancellationToken = default)
            => this.GetJsonArrayAsync<PublisherInfo>("metadata.list_publishers", cancellationToken);

        /// <summary>
        /// Returns metadata for all publishers available in the Databento network.
        /// </summary>
        public PublisherInfo[] ListPublishers() => this.ListPublishersAsync().GetAwaiter().GetResult();

        /// <summary>
        /// Returns the field names and types available for <paramref name="schema"/>.
        /// </summary>
        /// <param name="schema">Schema identifier (e.g. <c>"trades"</c>).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public Task<FieldInfo[]> ListFieldsAsync(string schema, CancellationToken cancellationToken = default)
            => this.GetJsonArrayAsync<FieldInfo>("metadata.list_fields?schema=" + Uri.EscapeDataString(schema) + "&encoding=json", cancellationToken);

        /// <summary>
        /// Returns the field names and types available for <paramref name="schema"/>.
        /// </summary>
        /// <param name="schema">Schema identifier (e.g. <c>"trades"</c>).</param>
        public FieldInfo[] ListFields(string schema) => this.ListFieldsAsync(schema).GetAwaiter().GetResult();

        /// <summary>
        /// Returns per-schema unit prices for <paramref name="dataset"/>.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public Task<UnitPriceInfo[]> ListUnitPricesAsync(string dataset, CancellationToken cancellationToken = default)
            => this.GetJsonArrayAsync<UnitPriceInfo>("metadata.list_unit_prices?dataset=" + Uri.EscapeDataString(dataset), cancellationToken);

        /// <summary>
        /// Returns per-schema unit prices for <paramref name="dataset"/>.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        public UnitPriceInfo[] ListUnitPrices(string dataset) => this.ListUnitPricesAsync(dataset).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the data-quality condition of <paramref name="dataset"/> on one day, or <c>null</c> when the dataset has no entry for that day (a weekend, or before the dataset starts);
        /// a day after its available end throws <see cref="DatabentoHttpException"/>. When <paramref name="date"/> is omitted the most recent day is returned,
        /// which downloads the dataset's whole daily history.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="date">Optional ISO-8601 date string (e.g. <c>"2024-01-15"</c>).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task<DatasetCondition> GetDatasetConditionAsync(string dataset, string date = null, CancellationToken cancellationToken = default)
        {
            DatasetCondition[] conditions = await this.ListConditionsAsync(dataset, date, date, cancellationToken).ConfigureAwait(false);

            // ISO dates order as strings, so the latest day wins whatever order the API lists them in
            DatasetCondition latestCondition = null;
            foreach(DatasetCondition condition in conditions)
            {
                if(latestCondition == null || string.CompareOrdinal(condition.Date, latestCondition.Date) > 0)
                {
                    latestCondition = condition;
                }
            }

            return latestCondition;
        }

        /// <summary>
        /// Returns the data-quality condition of <paramref name="dataset"/> on one day, or <c>null</c> when the dataset has no entry for that day (a weekend, or before the dataset starts);
        /// a day after its available end throws <see cref="DatabentoHttpException"/>. When <paramref name="date"/> is omitted the most recent day is returned,
        /// which downloads the dataset's whole daily history.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="date">Optional ISO-8601 date string (e.g. <c>"2024-01-15"</c>).</param>
        public DatasetCondition GetDatasetCondition(string dataset, string date = null)
            => this.GetDatasetConditionAsync(dataset, date).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the available date range for <paramref name="dataset"/>.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task<DateRange> GetDatasetRangeAsync(string dataset, CancellationToken cancellationToken = default)
        {
            string path = "metadata.get_dataset_range?dataset=" + Uri.EscapeDataString(dataset);
            string json = await this.GetRawJsonAsync(path, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<DateRange>(json, RecordDeserializeOptions);
        }

        /// <summary>
        /// Returns the available date range for <paramref name="dataset"/>.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        public DateRange GetDatasetRange(string dataset) => this.GetDatasetRangeAsync(dataset).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the daily data-quality conditions of <paramref name="dataset"/>, oldest first, optionally limited to a date range.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="startDate">Optional ISO-8601 start date string (inclusive), e.g. <c>"2024-01-01"</c>.</param>
        /// <param name="endDate">Optional ISO-8601 end date string (inclusive), e.g. <c>"2024-01-31"</c>.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task<DatasetCondition[]> ListConditionsAsync(string dataset, string startDate = null, string endDate = null, CancellationToken cancellationToken = default)
        {
            StringBuilder pathBuilder = new StringBuilder("metadata.get_dataset_condition?dataset=").Append(Uri.EscapeDataString(dataset));
            if(!string.IsNullOrEmpty(startDate))
            {
                pathBuilder.Append("&start_date=").Append(Uri.EscapeDataString(startDate));
            }

            if(!string.IsNullOrEmpty(endDate))
            {
                pathBuilder.Append("&end_date=").Append(Uri.EscapeDataString(endDate));
            }

            string json = await this.GetRawJsonAsync(pathBuilder.ToString(), cancellationToken).ConfigureAwait(false);

            // the API answers with a JSON array, one element per day
            DatasetCondition[] results = JsonSerializer.Deserialize<DatasetCondition[]>(json, RecordDeserializeOptions) ?? Array.Empty<DatasetCondition>();
            foreach(DatasetCondition condition in results)
            {
                // the API doesn't send the dataset
                condition.Dataset = dataset;
            }

            return results;
        }

        /// <summary>
        /// Returns the daily data-quality conditions of <paramref name="dataset"/>, oldest first, optionally limited to a date range.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="startDate">Optional ISO-8601 start date string (inclusive).</param>
        /// <param name="endDate">Optional ISO-8601 end date string (inclusive).</param>
        public DatasetCondition[] ListConditions(string dataset, string startDate = null, string endDate = null)
            => this.ListConditionsAsync(dataset, startDate, endDate).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the estimated record count for a query without transferring the actual data. Useful for capacity planning and cost estimation before submitting a full request.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="symbols">Instrument symbols; pass <see cref="DatabentoConstants.AllSymbols"/> as the sole entry for the full dataset.</param>
        /// <param name="schema">Schema identifier (e.g. <c>"trades"</c>).</param>
        /// <param name="startUtc">Inclusive range start (UTC).</param>
        /// <param name="endUtc">Exclusive range end (UTC).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task<long> GetRecordCountAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            string json = await this.PostRawJsonAsync("metadata.get_record_count", BuildMetadataCountForm(dataset, symbols, schema, startUtc, endUtc), cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<long>(json, RecordDeserializeOptions);
        }

        /// <summary>
        /// Returns the estimated record count for a query without transferring the actual data.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="symbols">Instrument symbols.</param>
        /// <param name="schema">Schema identifier.</param>
        /// <param name="startUtc">Inclusive range start (UTC).</param>
        /// <param name="endUtc">Exclusive range end (UTC).</param>
        public long GetRecordCount(string dataset, IReadOnlyList<string> symbols, string schema, DateTimeOffset startUtc, DateTimeOffset endUtc)
            => this.GetRecordCountAsync(dataset, symbols, schema, startUtc, endUtc).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the billable uncompressed size in bytes for a query without transferring the actual data.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="symbols">Instrument symbols; pass <see cref="DatabentoConstants.AllSymbols"/> as the sole entry for the full dataset.</param>
        /// <param name="schema">Schema identifier (e.g. <c>"trades"</c>).</param>
        /// <param name="startUtc">Inclusive range start (UTC).</param>
        /// <param name="endUtc">Exclusive range end (UTC).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task<long> GetBillableSizeAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            string json = await this.PostRawJsonAsync("metadata.get_billable_size", BuildMetadataCountForm(dataset, symbols, schema, startUtc, endUtc), cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<long>(json, RecordDeserializeOptions);
        }

        /// <summary>
        /// Returns the billable uncompressed size in bytes for a query without transferring the actual data.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="symbols">Instrument symbols.</param>
        /// <param name="schema">Schema identifier.</param>
        /// <param name="startUtc">Inclusive range start (UTC).</param>
        /// <param name="endUtc">Exclusive range end (UTC).</param>
        public long GetBillableSize(string dataset, IReadOnlyList<string> symbols, string schema, DateTimeOffset startUtc, DateTimeOffset endUtc)
            => this.GetBillableSizeAsync(dataset, symbols, schema, startUtc, endUtc).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the estimated cost in USD for a query without transferring the actual data.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="symbols">Instrument symbols; pass <see cref="DatabentoConstants.AllSymbols"/> as the sole entry for the full dataset.</param>
        /// <param name="schema">Schema identifier (e.g. <c>"trades"</c>).</param>
        /// <param name="startUtc">Inclusive range start (UTC).</param>
        /// <param name="endUtc">Exclusive range end (UTC).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task<double> GetCostAsync(
            string dataset,
            IReadOnlyList<string> symbols,
            string schema,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            CancellationToken cancellationToken = default)
        {
            string json = await this.PostRawJsonAsync("metadata.get_cost", BuildMetadataCountForm(dataset, symbols, schema, startUtc, endUtc), cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<double>(json, RecordDeserializeOptions);
        }

        /// <summary>
        /// Returns the estimated cost in USD for a query without transferring the actual data.
        /// </summary>
        /// <param name="dataset">The dataset identifier.</param>
        /// <param name="symbols">Instrument symbols.</param>
        /// <param name="schema">Schema identifier.</param>
        /// <param name="startUtc">Inclusive range start (UTC).</param>
        /// <param name="endUtc">Exclusive range end (UTC).</param>
        public double GetCost(string dataset, IReadOnlyList<string> symbols, string schema, DateTimeOffset startUtc, DateTimeOffset endUtc)
            => this.GetCostAsync(dataset, symbols, schema, startUtc, endUtc).GetAwaiter().GetResult();

        // ================================================================
        // Symbology
        // ================================================================

        /// <summary>
        /// Resolves symbols from one symbology type to another for a given date range.
        /// </summary>
        /// <param name="request">The resolution request parameters.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task<SymbologyResolution> ResolveSymbolsAsync(SymbologyRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            // The symbology.resolve endpoint requires form-encoded POST (not JSON body).
            List<KeyValuePair<string, string>> form = new List<KeyValuePair<string, string>>();
            if(!string.IsNullOrEmpty(request.Dataset))
                form.Add(new KeyValuePair<string, string>("dataset", request.Dataset));
            if(request.Symbols != null && request.Symbols.Length > 0)
            {
                // One comma-joined field: the endpoint keeps only the last of repeated "symbols" fields.
                form.Add(new KeyValuePair<string, string>("symbols", string.Join(",", request.Symbols)));
            }
            if(!string.IsNullOrEmpty(request.StypeIn))
                form.Add(new KeyValuePair<string, string>("stype_in", request.StypeIn));
            if(!string.IsNullOrEmpty(request.StypeOut))
                form.Add(new KeyValuePair<string, string>("stype_out", request.StypeOut));
            if(!string.IsNullOrEmpty(request.StartDate))
                form.Add(new KeyValuePair<string, string>("start_date", request.StartDate));
            if(!string.IsNullOrEmpty(request.EndDate))
                form.Add(new KeyValuePair<string, string>("end_date", request.EndDate));

            string json = await this.PostRawJsonAsync("symbology.resolve", form, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<SymbologyResolution>(json, RecordDeserializeOptions);
        }

        /// <summary>
        /// Resolves symbols from one symbology type to another for a given date range.
        /// </summary>
        /// <param name="request">The resolution request parameters.</param>
        public SymbologyResolution ResolveSymbols(SymbologyRequest request)
            => this.ResolveSymbolsAsync(request).GetAwaiter().GetResult();
    }
}
