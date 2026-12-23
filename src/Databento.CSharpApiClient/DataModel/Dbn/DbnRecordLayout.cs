using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// Reads a whole DBN record, header first, from its bytes in place.
    /// </summary>
    /// <typeparam name="TRecord">Record type</typeparam>
    /// <param name="recordBytes">The record's bytes, as many as its length byte gives</param>
    internal delegate TRecord DbnSpanRecordReader<TRecord>(ReadOnlySpan<byte> recordBytes);

    /// <summary>
    /// How one DBN schema's records are decoded and encoded: which record types it holds, how a record's body is read, how a record is written and, for the records that carry one,
    /// how its symbol is found from the stream's symbol mappings.
    /// </summary>
    /// <typeparam name="TRecord">Record type</typeparam>
    internal sealed class DbnRecordLayout<TRecord>
    {
        public DbnRecordLayout(
            string name,
            Func<RType, bool> acceptsRecordType,
            DbnSpanRecordReader<TRecord> readRecord,
            Action<TRecord, BinaryWriter, byte> writeRecord,
            Action<TRecord, DbnSymbolMap> assignSymbol = null)
        {
            this.Name = name;
            this.Accepts = acceptsRecordType;
            this.Read = readRecord;
            this.Write = writeRecord;
            this.AssignSymbol = assignSymbol;
        }

        /// <summary>
        /// Gets the schema's name, as error messages show it.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets whether a record type belongs to the schema.
        /// </summary>
        public Func<RType, bool> Accepts { get; }

        /// <summary>
        /// Gets the reader of a whole record, header first, from its bytes in place.
        /// </summary>
        public DbnSpanRecordReader<TRecord> Read { get; }

        /// <summary>
        /// Gets the writer of a whole record, header first, in the layout of the given DBN version.
        /// </summary>
        public Action<TRecord, BinaryWriter, byte> Write { get; }

        /// <summary>
        /// Gets what sets a record's symbol from the stream's symbol mappings; <see langword="null"/> for records without one.
        /// </summary>
        public Action<TRecord, DbnSymbolMap> AssignSymbol { get; }
    }
}
