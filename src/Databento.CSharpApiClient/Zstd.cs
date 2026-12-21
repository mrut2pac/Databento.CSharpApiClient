using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.JsonSupport;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Zstandard decompression: the built-in <c>System.IO.Compression.ZstandardStream</c> on .NET 11, and ZstdSharp, a pure C# port of zstd, on .NET 8, which has none.
    /// Both read a stream of several frames one after another as one stream, as a file written in pieces holds them, and both report a corrupt or cut-short frame as
    /// <see cref="InvalidDataException"/>, as the built-in decoders do.
    /// </summary>
    internal static class Zstd
    {
        /// <summary>The bytes every zstd frame starts with, <c>28 B5 2F FD</c>.</summary>
        private static readonly byte[] FrameMagic = { 0x28, 0xB5, 0x2F, 0xFD };

        /// <summary>Creates a stream that reads <paramref name="compressed"/> decompressed.</summary>
        /// <param name="compressed">Zstd frames, positioned at the first.</param>
        /// <param name="leaveOpen">Whether disposing the decompressing stream leaves <paramref name="compressed"/> open.</param>
        public static Stream CreateDecompressor(Stream compressed, bool leaveOpen)
        {
#if NET11_0_OR_GREATER
            return new System.IO.Compression.ZstandardStream(compressed, System.IO.Compression.CompressionMode.Decompress, leaveOpen);
#else
            return new ZstdSharpDecompressor(new ZstdSharp.DecompressionStream(compressed, 0, true, leaveOpen));
#endif
        }

        /// <summary>
        /// Reads the start of <paramref name="stream"/> and gives a stream of its data: decompressed when it starts with a zstd frame, as read otherwise. Either way the returned stream reads the
        /// data from its first byte, and disposing it leaves <paramref name="stream"/> open.
        /// </summary>
        /// <param name="stream">Data positioned at its start, compressed or not.</param>
        /// <param name="cancellationToken">Cancels the read of the start.</param>
        public static async Task<Stream> DecompressIfFramedAsync(Stream stream, CancellationToken cancellationToken)
        {
            byte[] start = new byte[FrameMagic.Length];
            int read = await stream.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            Stream data = new PrefixedStream(start, read, stream);
            return read == FrameMagic.Length && start.AsSpan().SequenceEqual(FrameMagic) ? CreateDecompressor(data, leaveOpen: false) : data;
        }

#if !NET11_0_OR_GREATER
        /// <summary>
        /// Reads ZstdSharp's decompressing stream, reporting a corrupt frame (<see cref="ZstdSharp.ZstdException"/>) or one cut short (<see cref="EndOfStreamException"/>) as
        /// <see cref="InvalidDataException"/>, as .NET 11's built-in decoder does; any other failure, such as the connection's, passes as it is.
        /// </summary>
        private sealed class ZstdSharpDecompressor : Stream
        {
            private readonly Stream inner;

            public ZstdSharpDecompressor(Stream inner)
            {
                this.inner = inner;
            }

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                return this.Read(buffer.AsSpan(offset, count));
            }

            public override int Read(Span<byte> buffer)
            {
                try
                {
                    return this.inner.Read(buffer);
                }
                catch(Exception ex) when(IsBadData(ex))
                {
                    throw new InvalidDataException("Malformed Zstandard data: " + ex.Message, ex);
                }
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                try
                {
                    return await this.inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                }
                catch(Exception ex) when(IsBadData(ex))
                {
                    throw new InvalidDataException("Malformed Zstandard data: " + ex.Message, ex);
                }
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if(disposing)
                {
                    this.inner.Dispose();
                }

                base.Dispose(disposing);
            }

            private static bool IsBadData(Exception ex)
            {
                return ex is ZstdSharp.ZstdException || ex is EndOfStreamException;
            }
        }
#endif
    }
}
