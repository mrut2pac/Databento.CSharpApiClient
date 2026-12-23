using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// Decodes a DBN stream one record at a time: the metadata first, then each record as soon as its bytes have arrived, so a caller holds one record at a time however long the stream is.
    /// A stream that starts with a zstd frame, such as a <c>.dbn.zst</c> file or a zstd-compressed response, is decompressed as it is read. The stream is read to its end and left open.
    /// </summary>
    internal static class DbnDecoder
    {
        /// <summary>
        /// Size of the buffer the records are read into, many at a time; it holds the longest record, 1020 bytes, many times over.
        /// </summary>
        internal const int BufferBytes = 64 * 1024;

        private const int PreludeBytes = 8;

        public static async IAsyncEnumerable<TRecord> DecodeAsync<TRecord>(
            Stream dbnStream,
            DbnRecordLayout<TRecord> layout,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            using(Stream plainDbnStream = await Zstd.DecompressIfFramedAsync(dbnStream, cancellationToken).ConfigureAwait(false))
            {
                await foreach(TRecord record in DecodeDataAsync(plainDbnStream, layout, cancellationToken).ConfigureAwait(false))
                {
                    yield return record;
                }
            }
        }

        private static async IAsyncEnumerable<TRecord> DecodeDataAsync<TRecord>(
            Stream dbnStream,
            DbnRecordLayout<TRecord> layout,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            DbnMetadata metadata = await ReadMetadataAsync(dbnStream, cancellationToken).ConfigureAwait(false);
            DbnSymbolMap symbolMap = layout.AssignSymbol == null ? null : new DbnSymbolMap(metadata);

            // each read fills what the buffer has free, and every whole record in it is parsed in place before the next read; a
            // record cut by the end of what was read moves to the front of the buffer, and the next read completes it. The buffer
            // is rented, so decoding many short streams, such as a day file each, does not allocate one each time
            byte[] readBuffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
            try
            {
                int recordStart = 0;
                int bufferedEnd = 0;
                while(true)
                {
                    while(bufferedEnd > recordStart)
                    {
                        // a record's first byte is its length in 4-byte words, so a record never exceeds 1020 bytes
                        int recordLength = readBuffer[recordStart] * 4;
                        if(recordLength < DbnRecordHeader.SizeBytes)
                        {
                            throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "Invalid DBN record length {0}.", recordLength));
                        }

                        if(bufferedEnd - recordStart < recordLength)
                        {
                            break;
                        }

                        cancellationToken.ThrowIfCancellationRequested();
                        RType recordType = (RType)readBuffer[recordStart + 1];
                        if(!layout.Accepts(recordType))
                        {
                            throw new InvalidDataException(
                                string.Format(CultureInfo.InvariantCulture, "Unexpected rtype 0x{0:X2} in {1} stream.", (byte)recordType, layout.Name));
                        }

                        TRecord record = layout.Read(readBuffer.AsSpan(recordStart, recordLength));
                        recordStart += recordLength;
                        layout.AssignSymbol?.Invoke(record, symbolMap);
                        yield return record;
                    }

                    Buffer.BlockCopy(readBuffer, recordStart, readBuffer, 0, bufferedEnd - recordStart);
                    bufferedEnd -= recordStart;
                    recordStart = 0;

                    cancellationToken.ThrowIfCancellationRequested();
                    int bytesRead = await dbnStream.ReadAsync(readBuffer.AsMemory(bufferedEnd), cancellationToken).ConfigureAwait(false);
                    if(bytesRead == 0)
                    {
                        if(bufferedEnd > 0)
                        {
                            throw new InvalidDataException("Truncated DBN record.");
                        }

                        yield break;
                    }

                    bufferedEnd += bytesRead;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(readBuffer);
            }
        }

        /// <summary>
        /// Reads a DBN stream's metadata, and nothing past it, so the records that follow are left for the caller to read.
        /// </summary>
        internal static async Task<DbnMetadata> ReadMetadataAsync(Stream dbnStream, CancellationToken cancellationToken)
        {
            byte[] prelude = new byte[PreludeBytes];
            await ReadExactlyAsync(dbnStream, prelude, "Truncated DBN metadata.", cancellationToken).ConfigureAwait(false);

            // checked before the length is trusted: anything else, such as an HTML error page, would otherwise have its bytes
            // read as a metadata length of up to 2 GB
            if(prelude[0] != (byte)'D' || prelude[1] != (byte)'B' || prelude[2] != (byte)'N')
            {
                throw new InvalidDataException("Not DBN data: it does not start with 'DBN', neither as it is nor once Zstandard-decompressed.");
            }

            uint metadataLength = BinaryPrimitives.ReadUInt32LittleEndian(prelude.AsSpan(4));
            if(metadataLength > int.MaxValue - PreludeBytes)
            {
                throw new InvalidDataException("Metadata length overflow.");
            }

            byte[] metadataBlock = new byte[PreludeBytes + (int)metadataLength];
            prelude.CopyTo(metadataBlock, 0);
            await ReadExactlyAsync(dbnStream, metadataBlock.AsMemory(PreludeBytes), "Truncated DBN metadata.", cancellationToken).ConfigureAwait(false);

            using(MemoryStream metadataStream = new MemoryStream(metadataBlock, writable: false))
            using(BinaryReader metadataReader = new BinaryReader(metadataStream))
            {
                try
                {
                    return DbnMetadata.ReadFromBinaryReader(metadataReader);
                }
                catch(EndOfStreamException ex)
                {
                    throw new InvalidDataException("Malformed DBN metadata: its contents overrun its length.", ex);
                }
            }
        }

        private static async Task ReadExactlyAsync(Stream dbnStream, Memory<byte> destinationBytes, string truncatedMessage, CancellationToken cancellationToken)
        {
            try
            {
                await dbnStream.ReadExactlyAsync(destinationBytes, cancellationToken).ConfigureAwait(false);
            }
            catch(EndOfStreamException ex)
            {
                throw new InvalidDataException(truncatedMessage, ex);
            }
        }
    }
}
