using System;
using System.IO;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Compresses a session's bytes into one zstd frame as a live gateway sends it: each piece is flushed as it is written, so it can be decompressed before the frame ends, which it does only
    /// on <see cref="Finish"/>. Uses ZstdSharp, so the client's decompressor on .NET 11, the built-in one, reads another implementation's output.
    /// </summary>
    internal sealed class ZstdFrameWriter : IDisposable
    {
        private readonly MemoryStream compressedStream = new MemoryStream();
        private readonly ZstdSharp.CompressionStream zstdStream;
        private int sentLength;

        public ZstdFrameWriter()
        {
            this.zstdStream = new ZstdSharp.CompressionStream(this.compressedStream, 3, 0, leaveOpen: true);
        }

        /// <summary>
        /// Compresses and flushes the bytes, and gives the compressed bytes not given before.
        /// </summary>
        public byte[] Next(byte[] plainBytes)
        {
            this.zstdStream.Write(plainBytes);
            this.zstdStream.Flush();
            return this.TakeNew();
        }

        /// <summary>
        /// Ends the frame, and gives the compressed bytes not given before.
        /// </summary>
        public byte[] Finish()
        {
            this.zstdStream.Dispose();
            return this.TakeNew();
        }

        public void Dispose()
        {
            this.zstdStream.Dispose();
            this.compressedStream.Dispose();
        }

        private byte[] TakeNew()
        {
            byte[] compressedBytes = this.compressedStream.ToArray();
            byte[] nextBytes = compressedBytes.AsSpan(this.sentLength).ToArray();
            this.sentLength = compressedBytes.Length;
            return nextBytes;
        }
    }
}
