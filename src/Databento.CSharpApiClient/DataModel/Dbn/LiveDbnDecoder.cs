using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// Reads a live gateway's DBN stream one record at a time, as the official C++ client's <c>LiveBlocking::NextRecord</c> does: the metadata once, then records of every type the
    /// session's subscriptions send, mixed in one stream, each read by its rtype into its record class. Each data record carries its contract's raw symbol from the symbol-mapping records
    /// before it (<see cref="LiveSymbolMap"/>); mapping, system and error records are returned as they are. An rtype the decoder does not know ends the stream with an error rather than being
    /// skipped, since it means a record the client cannot read in a stream it subscribed to itself.
    /// </summary>
    /// <remarks>
    /// Records are read from a rented buffer, many at a time, and parsed in place, as <see cref="DbnDecoder"/> reads them. The decoder does not own the stream, and one caller reads at a time.
    /// Disposing during a read is safe: the buffer goes back to the pool once the read returns, and the read ends with <see cref="ObjectDisposedException"/>. After any read throws, the decoder
    /// refuses further reads, since its place in the stream is lost; a new connection gets a new decoder, as the gateway sends a new session's metadata and mappings again.
    /// </remarks>
    internal sealed class LiveDbnDecoder : IDisposable
    {
        private readonly Stream stream;
        private byte[] buffer;
        private int start;
        private int end;
        private int currentLength;
        private bool metadataRead;
        private bool reading;
        private bool disposed;
        private bool faulted;

        /// <summary>
        /// Initialises a decoder of the stream, which it reads but does not dispose.
        /// </summary>
        /// <param name="stream">The session's stream, positioned at the start of its DBN metadata</param>
        public LiveDbnDecoder(Stream stream)
        {
            ArgumentNullException.ThrowIfNull(stream);
            this.stream = stream;
            this.buffer = ArrayPool<byte>.Shared.Rent(DbnDecoder.BufferBytes);
        }

        /// <summary>
        /// Gets or sets whether records of rtype 0x01 are tbbo records rather than MBP-1 records. Up to DBN version 3 both schemas send that rtype in the same layout, so the session sets this
        /// when it subscribes to tbbo; it may change between reads. Records of rtype 0xC5, tbbo's own from DBN version 4, are always tbbo.
        /// </summary>
        public bool Mbp1RecordsAreTbbo { get; set; }

        /// <summary>
        /// Gets the symbols of the session's instruments, as the symbol-mapping records read so far give them.
        /// </summary>
        public LiveSymbolMap Symbols { get; } = new LiveSymbolMap();

        /// <summary>
        /// Gets the bytes of the record <see cref="NextRecordAsync"/> last returned, valid until it is called again.
        /// </summary>
        public ReadOnlyMemory<byte> CurrentRecordBytes => this.disposed ? ReadOnlyMemory<byte>.Empty : this.buffer.AsMemory(this.start, this.currentLength);

        /// <summary>
        /// Reads the stream's metadata, which comes before its records.
        /// </summary>
        /// <param name="cancellationToken">Cancels the read</param>
        /// <exception cref="InvalidOperationException">The metadata has been read already, or an earlier read failed.</exception>
        /// <exception cref="InvalidDataException">The stream is not DBN, or its metadata is cut short or malformed.</exception>
        public async Task<DbnMetadata> ReadMetadataAsync(CancellationToken cancellationToken)
        {
            this.ThrowIfUnusable();
            if(this.metadataRead)
            {
                throw new InvalidOperationException("The live stream's metadata has been read already.");
            }

            this.metadataRead = true;
            try
            {
                return await DbnDecoder.ReadMetadataAsync(this.stream, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                this.faulted = true;
                throw;
            }
        }

        /// <summary>
        /// Reads the next record, waiting for its bytes; <see langword="null"/> when the stream ends cleanly, between two records.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait</param>
        /// <exception cref="InvalidOperationException">The metadata has not been read yet, or an earlier read failed.</exception>
        /// <exception cref="InvalidDataException">A record is cut short by the end of the stream, has a length shorter than its header, or has an rtype the decoder does not know.</exception>
        public async ValueTask<IRecord> NextRecordAsync(CancellationToken cancellationToken)
        {
            this.ThrowIfUnusable();
            if(!this.metadataRead)
            {
                throw new InvalidOperationException("Read the live stream's metadata before its records.");
            }

            try
            {
                return await this.ReadRecordAsync(cancellationToken).ConfigureAwait(false);
            }
            catch(Exception ex) when(!(ex is ObjectDisposedException))
            {
                this.faulted = true;
                throw;
            }
        }

        /// <summary>
        /// Returns the decoder's buffer, or has the read in progress return it when it ends; the stream is left open.
        /// </summary>
        public void Dispose()
        {
            this.disposed = true;
            if(!this.reading)
            {
                this.ReturnBuffer();
            }
        }

        private async ValueTask<IRecord> ReadRecordAsync(CancellationToken cancellationToken)
        {
            this.start += this.currentLength;
            this.currentLength = 0;
            while(true)
            {
                if(this.end > this.start)
                {
                    // a record's first byte is its length in 4-byte words, so a record never exceeds 1020 bytes and always fits the buffer
                    int length = this.buffer[this.start] * 4;
                    if(length < DbnRecordHeader.SizeBytes)
                    {
                        throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "Invalid DBN record length {0}.", length));
                    }

                    if(this.end - this.start >= length)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        IRecord record = this.Decode(this.buffer.AsSpan(this.start, length));
                        this.currentLength = length;
                        return record;
                    }
                }

                // a record cut by the end of what was read moves to the front of the buffer, and the next read completes it
                Buffer.BlockCopy(this.buffer, this.start, this.buffer, 0, this.end - this.start);
                this.end -= this.start;
                this.start = 0;

                int read;
                this.reading = true;
                try
                {
                    read = await this.stream.ReadAsync(this.buffer.AsMemory(this.end), cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    this.reading = false;
                    if(this.disposed)
                    {
                        this.ReturnBuffer();
                    }
                }

                ObjectDisposedException.ThrowIf(this.disposed, this);
                if(read == 0)
                {
                    if(this.end > 0)
                    {
                        throw new InvalidDataException("Truncated DBN record: the live stream ended inside it.");
                    }

                    return null;
                }

                this.end += read;
            }
        }

        private void ThrowIfUnusable()
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            if(this.faulted)
            {
                throw new InvalidOperationException("An earlier read of the live stream failed, so the decoder no longer knows where its records start; a new connection takes a new decoder.");
            }
        }

        private void ReturnBuffer()
        {
            byte[] rented = this.buffer;
            this.buffer = null;
            if(rented != null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        private IRecord Decode(ReadOnlySpan<byte> record)
        {
            RType recordType = (RType)record[1];
            switch(recordType)
            {
                case RType.Mbp1:
                    return this.Mbp1RecordsAreTbbo ? this.DecodeTbbo(record) : this.DecodeMbp1(record);

                case RType.Mbp0:
                {
                    TradeRecordDbn trade = TradeRecordDbn.Read(record);
                    trade.Symbol = this.Symbols.Find(trade.InstrumentId);
                    return trade;
                }

                case RType.Mbp10:
                {
                    Mbp10RecordDbn mbp10 = Mbp10RecordDbn.Read(record);
                    mbp10.Symbol = this.Symbols.Find(mbp10.InstrumentId);
                    return mbp10;
                }

                case RType.Mbo:
                {
                    MboRecordDbn mbo = MboRecordDbn.Read(record);
                    mbo.Symbol = this.Symbols.Find(mbo.InstrumentId);
                    return mbo;
                }

                case RType.Status:
                {
                    StatusRecordDbn status = StatusRecordDbn.Read(record);
                    status.Symbol = this.Symbols.Find(status.InstrumentId);
                    return status;
                }

                case RType.InstrumentDef:
                {
                    DefinitionRecordDbn definition = DefinitionRecordDbn.Read(record);
                    definition.Symbol = this.Symbols.Find(definition.InstrumentId);
                    return definition;
                }

                case RType.Imbalance:
                {
                    ImbalanceRecordDbn imbalance = ImbalanceRecordDbn.Read(record);
                    imbalance.Symbol = this.Symbols.Find(imbalance.InstrumentId);
                    return imbalance;
                }

                case RType.Statistics:
                {
                    StatisticsRecordDbn statistics = StatisticsRecordDbn.Read(record);
                    statistics.Symbol = this.Symbols.Find(statistics.InstrumentId);
                    return statistics;
                }

                case RType.Cmbp1:
                {
                    Cmbp1RecordDbn cmbp1 = Cmbp1RecordDbn.Read(record);
                    cmbp1.Symbol = this.Symbols.Find(cmbp1.InstrumentId);
                    return cmbp1;
                }

                case RType.Tcbbo:
                {
                    TcbboRecordDbn tcbbo = TcbboRecordDbn.Read(record);
                    tcbbo.Symbol = this.Symbols.Find(tcbbo.InstrumentId);
                    return tcbbo;
                }

                case RType.Tbbo:
                    return this.DecodeTbbo(record);

                case RType.Ohlcv1S:
                case RType.Ohlcv1M:
                case RType.Ohlcv1H:
                case RType.Ohlcv1D:
                case RType.OhlcvEod:
                {
                    OhlcvRecordDbn ohlcv = OhlcvRecordDbn.Read(record);
                    ohlcv.Symbol = this.Symbols.Find(ohlcv.InstrumentId);
                    return ohlcv;
                }

                case RType.Cbbo1S:
                case RType.Cbbo1M:
                {
                    CbboRecordDbn cbbo = CbboRecordDbn.Read(record);
                    cbbo.Symbol = this.Symbols.Find(cbbo.InstrumentId);
                    return cbbo;
                }

                case RType.Bbo1S:
                case RType.Bbo1M:
                {
                    BboRecordDbn bbo = BboRecordDbn.Read(record);
                    bbo.Symbol = this.Symbols.Find(bbo.InstrumentId);
                    return bbo;
                }

                case RType.SymbolMapping:
                {
                    SymbolMappingRecordDbn mapping = SymbolMappingRecordDbn.Read(record);
                    this.Symbols.Apply(mapping);
                    return mapping;
                }

                case RType.System:
                    return SystemRecordDbn.Read(record);

                case RType.Error:
                    return ErrorRecordDbn.Read(record);

                default:
                    throw new InvalidDataException(
                        string.Format(CultureInfo.InvariantCulture, "Unexpected rtype 0x{0:X2} in the live stream: the client does not read this record type.", (byte)recordType));
            }
        }

        private TbboRecordDbn DecodeTbbo(ReadOnlySpan<byte> record)
        {
            TbboRecordDbn tbbo = TbboRecordDbn.Read(record);
            tbbo.Symbol = this.Symbols.Find(tbbo.InstrumentId);
            return tbbo;
        }

        private Mbp1RecordDbn DecodeMbp1(ReadOnlySpan<byte> record)
        {
            Mbp1RecordDbn mbp1 = Mbp1RecordDbn.Read(record);
            mbp1.Symbol = this.Symbols.Find(mbp1.InstrumentId);
            return mbp1;
        }
    }
}
