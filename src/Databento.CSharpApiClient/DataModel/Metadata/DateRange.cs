using System;
using System.Collections.Generic;

using System.Text.Json.Serialization;

namespace Databento.CSharpApiClient.DataModel.Metadata
{
    /// <summary>
    /// Available date range returned by <c>metadata.get_dataset_range</c>.
    /// </summary>
    public sealed class DateRange
    {
        /// <summary>
        /// Earliest available data timestamp (inclusive).
        /// </summary>
        [JsonPropertyName("start")]
        public DateTimeOffset Start { get; set; }

        /// <summary>
        /// Latest available data timestamp (exclusive).
        /// </summary>
        [JsonPropertyName("end")]
        public DateTimeOffset End { get; set; }

        /// <summary>
        /// The available range of each schema the dataset serves, keyed by schema (e.g. <c>"mbo"</c>, <c>"ohlcv-1d"</c>).
        /// </summary>
        [JsonPropertyName("schema")]
        public Dictionary<string, SchemaRange> Schemas { get; set; }
    }
}
