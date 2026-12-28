using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// Consolidated/National Best Bid and Offer (CBBO) snapshot record, deserialized from a DBN binary stream. Corresponds to schemas <c>cbbo-1s</c> and <c>cbbo-1m</c>.
    /// </summary>
    public sealed class CbboRecordDbn : ICbboRecord
    {
        private const string TruncatedMessage = "Couldn't read CBBO record but consumed all input bytes!";

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.Cbbo1S"/> or <see cref="RType.Cbbo1M"/>).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher that contributed this snapshot.
        /// </summary>
        public ushort PublisherId { get; set; }

        /// <summary>
        /// Databento numeric instrument identifier.
        /// </summary>
        public uint InstrumentId { get; set; }

        /// <summary>
        /// Event timestamp at the venue, in UTC.
        /// </summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>
        /// Timestamp when the gateway received this message, in UTC.
        /// </summary>
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>
        /// Aggressor side of the last trade that triggered this update.
        /// </summary>
        public TradeAggressor Side { get; set; }

        /// <summary>
        /// Last trade price (converted from nano-integer to double).
        /// </summary>
        public double Price { get; set; }

        /// <summary>
        /// Last trade size in lots.
        /// </summary>
        public uint Size { get; set; }

        /// <summary>
        /// Message info flags.
        /// </summary>
        public MessageInfoBits Flags { get; set; }

        /// <summary>
        /// National best bid price.
        /// </summary>
        public double BidPrice { get; set; }

        /// <summary>
        /// National best ask price.
        /// </summary>
        public double AskPrice { get; set; }

        /// <summary>
        /// Quantity available at the national best bid.
        /// </summary>
        public uint BidSize { get; set; }

        /// <summary>
        /// Quantity available at the national best ask.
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
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes a CBBO record body from <paramref name="binaryReader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="binaryReader">Reader positioned immediately after the header bytes.</param>
        public static CbboRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader binaryReader)
        {
            return Read(DbnRecordReader.AfterHeader(header, binaryReader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static CbboRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static CbboRecordDbn Read(DbnRecordReader reader)
        {
            CbboRecordDbn record = new CbboRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.Price = reader.ReadPrice();
            record.Size = reader.ReadUInt32();
            reader.Skip(1); // reserved
            record.Side = ReadSide(reader.ReadByte());
            record.Flags = (MessageInfoBits)reader.ReadByte();
            reader.Skip(1); // reserved
            record.TsReceivedUtc = reader.ReadTimestamp();
            reader.Skip(8); // reserved: the level starts at body offset 32
            record.BidPrice = reader.ReadPrice();
            record.AskPrice = reader.ReadPrice();
            record.BidSize = reader.ReadUInt32();
            record.AskSize = reader.ReadUInt32();
            record.BidPublisherId = reader.ReadUInt16();
            reader.Skip(2); // reserved
            record.AskPublisherId = reader.ReadUInt16();
            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the 80-byte DBN layout <see cref="ReadFromBytes"/> reads. Undefined values are written as DBN's undefined values,
        /// and nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter recordWriter = new DbnRecordWriter(stackalloc byte[80]);
            recordWriter.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            recordWriter.WritePrice(this.Price, "price");
            recordWriter.WriteUInt32(this.Size);
            recordWriter.Skip(1); // reserved
            recordWriter.WriteSide(this.Side);
            recordWriter.WriteByte((byte)this.Flags);
            recordWriter.Skip(1); // reserved
            recordWriter.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            recordWriter.Skip(8); // reserved: the level starts at body offset 32
            recordWriter.WritePrice(this.BidPrice, "bid_px");
            recordWriter.WritePrice(this.AskPrice, "ask_px");
            recordWriter.WriteUInt32(this.BidSize);
            recordWriter.WriteUInt32(this.AskSize);
            recordWriter.WriteUInt16(this.BidPublisherId);
            recordWriter.Skip(2); // reserved
            recordWriter.WriteUInt16(this.AskPublisherId);
            recordWriter.WriteTo(writer);
        }

        private static TradeAggressor ReadSide(byte side)
        {
            switch((char)side)
            {
                case 'A': return TradeAggressor.Seller;
                case 'B': return TradeAggressor.Buyer;
                case 'N': return TradeAggressor.None;
                default: throw new InvalidDataException("Unexpected side value: " + side);
            }
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        double? ICbboRecord.Price => UndefinedValues.Price(this.Price);

        double? ICbboRecord.BidPrice => UndefinedValues.Price(this.BidPrice);

        double? ICbboRecord.AskPrice => UndefinedValues.Price(this.AskPrice);

        DateTime? ICbboRecord.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);
    }
}
