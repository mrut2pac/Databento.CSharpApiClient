using System;

using System.Text.Json.Serialization;

using Databento.CSharpApiClient.JsonSupport;

namespace Databento.CSharpApiClient.DataModel.Json
{
    /// <summary>
    /// A Market-by-Price depth-1 (top-of-book) record from the <c>mbp-1</c> schema (JSON encoding). Each message reflects a single order-book event (add/modify/delete/trade) plus the resulting best
    /// bid and offer. Corresponds to DBN rtype <c>Mbp1</c>.
    /// </summary>
    public sealed class Mbp1RecordJson : IMbp1Record, ISymbolRecord
    {
        /// <summary>
        /// Common record header (record type, publisher, instrument, event timestamp).
        /// </summary>
        [JsonPropertyName("hd")]
        public RecordHeaderJson Header { get; set; }

        /// <summary>
        /// Order price (display-scaled).
        /// </summary>
        [JsonPropertyName("price")]
        [JsonConverter(typeof(NanoPriceConverter))]
        public double Price { get; set; }

        /// <summary>
        /// Order quantity in lots.
        /// </summary>
        [JsonPropertyName("size")]
        [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
        public uint Size { get; set; }

        /// <summary>
        /// Order-book action that triggered this update.
        /// </summary>
        [JsonPropertyName("action")]
        [JsonConverter(typeof(OrderBookActionConverter))]
        public OrderBookAction Action { get; set; }

        /// <summary>
        /// Side of the triggering order.
        /// </summary>
        [JsonPropertyName("side")]
        [JsonConverter(typeof(TradeAggressorConverter))]
        public TradeAggressor Side { get; set; }

        /// <summary>
        /// Message info flags.
        /// </summary>
        [JsonPropertyName("flags")]
        [JsonConverter(typeof(FlagsConverter))]
        public MessageInfoBits Flags { get; set; }

        /// <summary>
        /// Price level at which the event occurred (0 = top of book).
        /// </summary>
        [JsonPropertyName("depth")]
        public uint Depth { get; set; }

        /// <summary>
        /// Timestamp when the gateway received this message, in UTC.
        /// </summary>
        [JsonPropertyName("ts_recv")]
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>
        /// Nanosecond latency delta from venue receipt to gateway receipt.
        /// </summary>
        [JsonPropertyName("ts_in_delta")]
        public long TsInDelta { get; set; }

        /// <summary>
        /// Venue sequence number for ordering within the same nanosecond.
        /// </summary>
        [JsonPropertyName("sequence")]
        public uint Sequence { get; set; }

        /// <summary>
        /// Best bid / best offer after applying this event.
        /// </summary>
        [JsonPropertyName("levels")]
        public Mbp1LevelJson[] Levels { get; set; }

        /// <summary>
        /// Gateway send timestamp (UTC). Present when <c>ts_out</c> was requested.
        /// </summary>
        [JsonPropertyName("ts_out")]
        public DateTime? TsOutUtc { get; set; }

        /// <summary>
        /// Convenience accessor for the single BBO level. <see langword="null"/> if <see cref="Levels"/> is empty.
        /// </summary>
        public Mbp1LevelJson Level1 => this.Levels?.Length > 0 ? this.Levels[0] : null;

        /// <summary>
        /// The requested symbol this record belongs to: from the response's symbol mapping when the request covered more than one symbol, otherwise the symbol requested.
        /// <see langword="null"/> for an <c>ALL_SYMBOLS</c> record the response leaves unmapped.
        /// </summary>
        [JsonPropertyName("symbol")]
        public string Symbol { get; set; }

        RType IRecord.RecordType => this.Header?.RecordType ?? default;

        ushort IRecord.PublisherId => this.Header?.PublisherId ?? 0;

        uint IRecord.InstrumentId => this.Header?.InstrumentId ?? 0;

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.Header?.TsEventUtc);

        double? IMbp1Record.Price => UndefinedValues.Price(this.Price);

        byte IMbp1Record.Depth => checked((byte)this.Depth);

        int IMbp1Record.TsInDelta => checked((int)this.TsInDelta);

        DateTime? IMbp1Record.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);

        double? IMbp1Record.BidPrice => UndefinedValues.Price(this.Level1?.BidPrice);

        double? IMbp1Record.AskPrice => UndefinedValues.Price(this.Level1?.AskPrice);

        uint IMbp1Record.BidSize => this.Level1?.BidSize ?? 0;

        uint IMbp1Record.AskSize => this.Level1?.AskSize ?? 0;

        uint IMbp1Record.BidCount => this.Level1?.BidCount ?? 0;

        uint IMbp1Record.AskCount => this.Level1?.AskCount ?? 0;
    }
}
