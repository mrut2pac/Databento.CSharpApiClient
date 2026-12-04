using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A single venue-local price level used by MBP-10, BBO, and TBBO DBN records.
    /// Each level occupies exactly 32 bytes on the wire.
    /// </summary>
    public sealed class Mbp1LevelDbn : IBookLevel
    {
        /// <summary>Size of a level in bytes.</summary>
        internal const int SizeBytes = 32;

        internal const string TruncatedMessage = "Truncated DBN BBO level.";

        /// <summary>Best bid price at this level (display-scaled).</summary>
        public double BidPrice { get; set; }

        /// <summary>Best ask price at this level (display-scaled).</summary>
        public double AskPrice { get; set; }

        /// <summary>Quantity available at the best bid (in lots).</summary>
        public uint BidSize { get; set; }

        /// <summary>Quantity available at the best ask (in lots).</summary>
        public uint AskSize { get; set; }

        /// <summary>Number of orders resting at the best bid.</summary>
        public uint BidCount { get; set; }

        /// <summary>Number of orders resting at the best ask.</summary>
        public uint AskCount { get; set; }

        /// <summary>Reads one 32-byte BBO level from <paramref name="reader"/>.</summary>
        /// <param name="reader">Reader positioned at the start of the level.</param>
        public static Mbp1LevelDbn ReadFromBytes(BinaryReader reader)
        {
            return Read(reader.ReadBytes(SizeBytes));
        }

        /// <summary>Reads one 32-byte BBO level from its bytes in place.</summary>
        /// <param name="level">The level's 32 bytes.</param>
        internal static Mbp1LevelDbn Read(ReadOnlySpan<byte> level)
        {
            DbnRecordReader reader = new DbnRecordReader(null, level, TruncatedMessage);
            Mbp1LevelDbn read = new Mbp1LevelDbn();
            read.BidPrice = reader.ReadPrice();
            read.AskPrice = reader.ReadPrice();
            read.BidSize = reader.ReadUInt32();
            read.AskSize = reader.ReadUInt32();
            read.BidCount = reader.ReadUInt32();
            read.AskCount = reader.ReadUInt32();
            return read;
        }

        /// <summary>
        /// Writes this level in the 32-byte layout <see cref="ReadFromBytes"/> reads;
        /// a <see cref="double.NaN"/> price is written as DBN's undefined price, and nothing is written when a price is refused.
        /// </summary>
        /// <param name="writer">Writer to write the level to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A price is out of the range of a DBN price.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter level = new DbnRecordWriter(stackalloc byte[32]);
            this.Write(ref level);
            level.WriteTo(writer);
        }

        internal static Mbp1LevelDbn Required(Mbp1LevelDbn level, string field)
        {
            return level ?? throw DbnFieldWriter.Invalid(field, "null", "a record's level must be set");
        }

        internal void Write(ref DbnRecordWriter record)
        {
            record.WritePrice(this.BidPrice, "bid_px");
            record.WritePrice(this.AskPrice, "ask_px");
            record.WriteUInt32(this.BidSize);
            record.WriteUInt32(this.AskSize);
            record.WriteUInt32(this.BidCount);
            record.WriteUInt32(this.AskCount);
        }

        double? IBookLevel.BidPrice => UndefinedValues.Price(this.BidPrice);

        double? IBookLevel.AskPrice => UndefinedValues.Price(this.AskPrice);
    }
}
