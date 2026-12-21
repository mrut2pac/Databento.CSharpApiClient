using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// Reads the live gateway's control messages, <c>\n</c>-ended lines, during the handshake. The gateway may send a line in pieces or several lines at once, and its session's bytes may follow
    /// the last line in the same read, so what is read past the last line is kept for <see cref="RestOfStream"/>.
    /// </summary>
    internal sealed class LiveControlLineReader
    {
        private const int MaxLineBytes = 64 * 1024;

        private readonly Stream stream;
        private byte[] buffer = new byte[1024];
        private int start;
        private int end;

        /// <summary>Initialises a reader of the stream's control lines; the stream is left open.</summary>
        /// <param name="stream">The connection to the gateway</param>
        public LiveControlLineReader(Stream stream)
        {
            this.stream = stream;
        }

        /// <summary>Reads the next line, without its <c>\n</c>; <see langword="null"/> when the stream ends before one.</summary>
        /// <param name="cancellationToken">Cancels the wait</param>
        /// <exception cref="DatabentoLiveException">The line is longer than any control message, so the gateway is not speaking the protocol.</exception>
        public async Task<string> ReadLineAsync(CancellationToken cancellationToken)
        {
            while(true)
            {
                int newline = Array.IndexOf(this.buffer, (byte)'\n', this.start, this.end - this.start);
                if(newline >= 0)
                {
                    string line = Encoding.UTF8.GetString(this.buffer, this.start, newline - this.start).TrimEnd('\r');
                    this.start = newline + 1;
                    return line;
                }

                if(this.end - this.start >= MaxLineBytes)
                {
                    throw new DatabentoLiveException(LiveFailureReason.GatewayError, "The live gateway sent a control message longer than " + MaxLineBytes + " bytes.");
                }

                Buffer.BlockCopy(this.buffer, this.start, this.buffer, 0, this.end - this.start);
                this.end -= this.start;
                this.start = 0;
                if(this.end == this.buffer.Length)
                {
                    Array.Resize(ref this.buffer, this.buffer.Length * 2);
                }

                int read = await this.stream.ReadAsync(this.buffer.AsMemory(this.end), cancellationToken).ConfigureAwait(false);
                if(read == 0)
                {
                    return null;
                }

                this.end += read;
            }
        }

        /// <summary>The stream from after the last line read: the bytes read past it, then the rest of the connection.</summary>
        public LiveConnectionReadStream RestOfStream()
        {
            return new LiveConnectionReadStream(this.buffer.AsSpan(this.start, this.end - this.start).ToArray(), this.stream);
        }
    }
}
