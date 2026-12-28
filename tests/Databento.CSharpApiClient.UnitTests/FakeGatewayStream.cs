using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// A live gateway's connection for the client's tests: the bytes the gateway sends are queued by the test, or by <see cref="OnLine"/> in answer to a line the client writes, and every line
    /// the client writes is kept. A read waits for queued bytes, ends with 0 once <see cref="End"/> is called, and fails with <see cref="ObjectDisposedException"/> once the stream is disposed.
    /// </summary>
    internal sealed class FakeGatewayStream : Stream
    {
        private readonly Channel<byte[]> incoming = Channel.CreateUnbounded<byte[]>();
        private readonly CancellationTokenSource closed = new CancellationTokenSource();
        private readonly StringBuilder written = new StringBuilder();
        private readonly List<string> lines = new List<string>();
        private byte[] currentBytes = Array.Empty<byte>();
        private int currentPosition;
        private int writesInFlight;
        private int maxWritesInFlight;

        /// <summary>
        /// Gets or sets the most bytes one read returns; 0 for no limit.
        /// </summary>
        public int MaxReadBytes { get; set; }

        /// <summary>
        /// Gets or sets whether writes fail with <see cref="IOException"/>, as on a connection the gateway reset.
        /// </summary>
        public bool FailWrites { get; set; }

        /// <summary>
        /// Gets or sets the gateway's answer to each line the client writes, called with the line without its newline.
        /// </summary>
        public Action<string> OnLine { get; set; }

        /// <summary>
        /// Gets or sets a wait each write of the client's makes before its bytes arrive, given the text written, so a test can hold a write open while the client is called again.
        /// </summary>
        public Func<string, Task> BeforeWrite { get; set; }

        /// <summary>
        /// Gets the most writes of the client's that were in progress at once; a client that sends one request at a time keeps it at 1.
        /// </summary>
        public int MaxWritesInFlight => Volatile.Read(ref this.maxWritesInFlight);

        /// <summary>
        /// Gets whether the client disposed the stream.
        /// </summary>
        public bool IsDisposed => this.closed.IsCancellationRequested;

        /// <summary>
        /// Gets the lines the client wrote, without their newlines.
        /// </summary>
        public IReadOnlyList<string> Lines
        {
            get
            {
                lock(this.lines)
                {
                    return this.lines.ToList();
                }
            }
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

        /// <summary>
        /// Queues bytes for the client to read.
        /// </summary>
        public void Send(byte[] sentBytes)
        {
            this.incoming.Writer.TryWrite(sentBytes);
        }

        /// <summary>
        /// Queues a control line, its newline added.
        /// </summary>
        public void SendLine(string line)
        {
            this.Send(Encoding.UTF8.GetBytes(line + "\n"));
        }

        /// <summary>
        /// Queues the gateway's greeting and CRAM challenge, and answers the auth line with the given reply.
        /// </summary>
        public void Handshake(string challenge, string authReply)
        {
            this.SendLine("lsg_version=0.9.4");
            this.SendLine("cram=" + challenge);
            Action<string> handleLine = this.OnLine;
            this.OnLine = line =>
            {
                if(line.StartsWith("auth=", StringComparison.Ordinal))
                {
                    this.SendLine(authReply);
                }

                handleLine?.Invoke(line);
            };
        }

        /// <summary>
        /// Ends the gateway's side: reads return 0 once the queued bytes are read.
        /// </summary>
        public void End()
        {
            this.incoming.Writer.TryComplete();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.IsDisposed, this);
            using(CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.closed.Token))
            {
                while(this.currentPosition == this.currentBytes.Length)
                {
                    bool hasMore;
                    try
                    {
                        hasMore = await this.incoming.Reader.WaitToReadAsync(linked.Token).ConfigureAwait(false);
                    }
                    catch(OperationCanceledException) when(this.IsDisposed && !cancellationToken.IsCancellationRequested)
                    {
                        throw new ObjectDisposedException(nameof(FakeGatewayStream));
                    }

                    if(!hasMore)
                    {
                        return 0;
                    }

                    if(this.incoming.Reader.TryRead(out byte[] nextBytes))
                    {
                        this.currentBytes = nextBytes;
                        this.currentPosition = 0;
                    }
                }

                int count = Math.Min(buffer.Length, this.currentBytes.Length - this.currentPosition);
                if(this.MaxReadBytes > 0)
                {
                    count = Math.Min(count, this.MaxReadBytes);
                }

                this.currentBytes.AsSpan(this.currentPosition, count).CopyTo(buffer.Span);
                this.currentPosition += count;
                return count;
            }
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            this.Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(this.IsDisposed, this);
            List<string> complete = new List<string>();
            lock(this.lines)
            {
                this.written.Append(Encoding.UTF8.GetString(buffer));
                string text = this.written.ToString();
                int newline;
                while((newline = text.IndexOf('\n')) >= 0)
                {
                    string line = text.Substring(0, newline);
                    this.lines.Add(line);
                    complete.Add(line);
                    text = text.Substring(newline + 1);
                }

                this.written.Clear().Append(text);
            }

            foreach(string line in complete)
            {
                this.OnLine?.Invoke(line);
            }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if(this.FailWrites)
            {
                throw new IOException("Connection reset by peer.");
            }

            int inFlight = Interlocked.Increment(ref this.writesInFlight);
            int maxWrites;
            while(inFlight > (maxWrites = Volatile.Read(ref this.maxWritesInFlight)) && Interlocked.CompareExchange(ref this.maxWritesInFlight, inFlight, maxWrites) != maxWrites)
            {
            }

            try
            {
                Func<string, Task> beforeWrite = this.BeforeWrite;
                if(beforeWrite != null)
                {
                    await beforeWrite(Encoding.UTF8.GetString(buffer.Span)).ConfigureAwait(false);
                }

                this.Write(buffer.Span);
            }
            finally
            {
                Interlocked.Decrement(ref this.writesInFlight);
            }
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                this.closed.Cancel();
            }

            base.Dispose(disposing);
        }
    }
}
