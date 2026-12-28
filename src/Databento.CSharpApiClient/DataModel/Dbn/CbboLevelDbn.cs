using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A single consolidated BBO price level used by TCBBO and CMBP-1 DBN records. Carries publisher IDs (bid_pb / ask_pb) instead of order counts. Each level occupies 32 bytes on the wire:
    /// each publisher ID is followed by 2 reserved bytes.
    /// </summary>
    public sealed class CbboLevelDbn
    {
        /// <summary>
        /// Size of a level in bytes.
        /// </summary>
        internal const int SizeBytes = 32;

        internal const string TruncatedMessage = "Truncated DBN consolidated BBO level.";

        /// <summary>
        /// National best bid price (display-scaled).
        /// </summary>
        public double BidPrice { get; set; }

        /// <summary>
        /// National best ask price (display-scaled).
        /// </summary>
        public double AskPrice { get; set; }

        /// <summary>
        /// Quantity available at the national best bid (in lots).
        /// </summary>
        public uint BidSize { get; set; }

        /// <summary>
        /// Quantity available at the national best ask (in lots).
        /// </summary>
        public uint AskSize { get; set; }

        /// <summary>
        /// Publisher ID of the venue contributing the best bid.
        /// </summary>
        public ushort BidPublisherId { get; set; }

        /// <summary>
        /// Publisher ID of the venue contributing the best ask.
        /// </summary>
        public ushort AskPublisherId { get; set; }

        /// <summary>
        /// Reads one 32-byte consolidated BBO level from <paramref name="reader"/>.
        /// </summary>
        /// <param name="reader">Reader positioned at the start of the level.</param>
        public static CbboLevelDbn ReadFromBytes(BinaryReader reader)
        {
            return Read(reader.ReadBytes(SizeBytes));
        }

        /// <summary>
        /// Reads one 32-byte consolidated BBO level from its bytes in place.
        /// </summary>
        /// <param name="levelBytes">The level's 32 bytes.</param>
        internal static CbboLevelDbn Read(ReadOnlySpan<byte> levelBytes)
        {
            DbnRecordReader reader = new DbnRecordReader(null, levelBytes, TruncatedMessage);
            CbboLevelDbn decodedLevel = new CbboLevelDbn();
            decodedLevel.BidPrice = reader.ReadPrice();
            decodedLevel.AskPrice = reader.ReadPrice();
            decodedLevel.BidSize = reader.ReadUInt32();
            decodedLevel.AskSize = reader.ReadUInt32();
            decodedLevel.BidPublisherId = reader.ReadUInt16();
            reader.Skip(2); // reserved
            decodedLevel.AskPublisherId = reader.ReadUInt16();
            reader.Skip(2); // reserved
            return decodedLevel;
        }

        /// <summary>
        /// Writes this level in the 32-byte layout <see cref="ReadFromBytes"/> reads; a <see cref="double.NaN"/> price is written as DBN's undefined price,
        /// and nothing is written when a price is refused.
        /// </summary>
        /// <param name="writer">Writer to write the level to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A price is out of the range of a DBN price.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter levelWriter = new DbnRecordWriter(stackalloc byte[32]);
            this.Write(ref levelWriter);
            levelWriter.WriteTo(writer);
        }

        internal static CbboLevelDbn Required(CbboLevelDbn level, string field)
        {
            return level ?? throw DbnFieldWriter.Invalid(field, "null", "a record's level must be set");
        }

        internal void Write(ref DbnRecordWriter recordWriter)
        {
            recordWriter.WritePrice(this.BidPrice, "bid_px");
            recordWriter.WritePrice(this.AskPrice, "ask_px");
            recordWriter.WriteUInt32(this.BidSize);
            recordWriter.WriteUInt32(this.AskSize);
            recordWriter.WriteUInt16(this.BidPublisherId);
            recordWriter.Skip(2); // reserved
            recordWriter.WriteUInt16(this.AskPublisherId);
            recordWriter.Skip(2); // reserved
        }
    }
}
