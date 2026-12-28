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

        private readonly Stream connectionStream;
        private byte[] readBuffer = new byte[1024];
        private int unreadStart;
        private int unreadEnd;

        /// <summary>
        /// Initializes a reader of the stream's control lines; the stream is left open.
        /// </summary>
        /// <param name="connectionStream">The connection to the gateway</param>
        public LiveControlLineReader(Stream connectionStream)
        {
            this.connectionStream = connectionStream;
        }

        /// <summary>
        /// Reads the next line, without its <c>\n</c>; <see langword="null"/> when the stream ends before one.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait</param>
        /// <exception cref="DatabentoLiveException">The line is longer than any control message, so the gateway is not speaking the protocol.</exception>
        public async Task<string> ReadLineAsync(CancellationToken cancellationToken)
        {
            while(true)
            {
                int newlineIndex = Array.IndexOf(this.readBuffer, (byte)'\n', this.unreadStart, this.unreadEnd - this.unreadStart);
                if(newlineIndex >= 0)
                {
                    string line = Encoding.UTF8.GetString(this.readBuffer, this.unreadStart, newlineIndex - this.unreadStart).TrimEnd('\r');
                    this.unreadStart = newlineIndex + 1;
                    return line;
                }

                if(this.unreadEnd - this.unreadStart >= MaxLineBytes)
                {
                    throw new DatabentoLiveException(LiveFailureReason.GatewayError, "The live gateway sent a control message longer than " + MaxLineBytes + " bytes.");
                }

                Buffer.BlockCopy(this.readBuffer, this.unreadStart, this.readBuffer, 0, this.unreadEnd - this.unreadStart);
                this.unreadEnd -= this.unreadStart;
                this.unreadStart = 0;
                if(this.unreadEnd == this.readBuffer.Length)
                {
                    Array.Resize(ref this.readBuffer, this.readBuffer.Length * 2);
                }

                int bytesRead = await this.connectionStream.ReadAsync(this.readBuffer.AsMemory(this.unreadEnd), cancellationToken).ConfigureAwait(false);
                if(bytesRead == 0)
                {
                    return null;
                }

                this.unreadEnd += bytesRead;
            }
        }

        /// <summary>
        /// The stream from after the last line read: the bytes read past it, then the rest of the connection.
        /// </summary>
        public LiveConnectionReadStream RestOfStream()
        {
            return new LiveConnectionReadStream(this.readBuffer.AsSpan(this.unreadStart, this.unreadEnd - this.unreadStart).ToArray(), this.connectionStream);
        }
    }
}
