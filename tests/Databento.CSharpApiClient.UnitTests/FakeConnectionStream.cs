using System;
using System.IO;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// A connection to a server that takes any request and answers with fixed bytes, then closes. With a read failure it breaks instead of answering,
    /// as a connection that is reset does.
    /// </summary>
    internal sealed class FakeConnectionStream : Stream
    {
        private readonly MemoryStream response;

        private readonly IOException readFailure;

        /// <param name="response">What the server sends before it closes the connection; empty for one that closes without an answer</param>
        /// <param name="readFailure">What reading the answer throws, or <c>null</c> to send it</param>
        public FakeConnectionStream(byte[] response, IOException readFailure = null)
        {
            this.response = new MemoryStream(response);
            this.readFailure = readFailure;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if(this.readFailure != null)
            {
                throw this.readFailure;
            }

            return this.response.Read(buffer, offset, count);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }
}
