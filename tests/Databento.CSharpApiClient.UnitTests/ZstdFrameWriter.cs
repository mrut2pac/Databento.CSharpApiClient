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
        private readonly MemoryStream compressed = new MemoryStream();
        private readonly ZstdSharp.CompressionStream zstd;
        private int sent;

        public ZstdFrameWriter()
        {
            this.zstd = new ZstdSharp.CompressionStream(this.compressed, 3, 0, leaveOpen: true);
        }

        /// <summary>Compresses and flushes the bytes, and gives the compressed bytes not given before.</summary>
        public byte[] Next(byte[] data)
        {
            this.zstd.Write(data);
            this.zstd.Flush();
            return this.TakeNew();
        }

        /// <summary>Ends the frame, and gives the compressed bytes not given before.</summary>
        public byte[] Finish()
        {
            this.zstd.Dispose();
            return this.TakeNew();
        }

        public void Dispose()
        {
            this.zstd.Dispose();
            this.compressed.Dispose();
        }

        private byte[] TakeNew()
        {
            byte[] all = this.compressed.ToArray();
            byte[] next = all.AsSpan(this.sent).ToArray();
            this.sent = all.Length;
            return next;
        }
    }
}
