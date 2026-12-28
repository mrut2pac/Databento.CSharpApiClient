using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.IntegrationTests
{
    /// <summary>
    /// Passes the connections made to a local port on to a live gateway, byte for byte, until <see cref="Cut"/> drops them: a lost connection to the real gateway, whenever a test wants one.
    /// </summary>
    internal sealed class GatewayRelay : IDisposable
    {
        private const int GatewayPort = 13000;

        private readonly string gatewayHost;
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource disposeCancellation = new CancellationTokenSource();
        private readonly List<TcpClient> connections = new List<TcpClient>();

        public GatewayRelay(string gatewayHost)
        {
            this.gatewayHost = gatewayHost;
            this.listener.Start();
            _ = this.AcceptAsync();
        }

        public int Port => ((IPEndPoint)this.listener.LocalEndpoint).Port;

        /// <summary>
        /// Drops every connection; new ones are passed on again.
        /// </summary>
        public void Cut()
        {
            lock(this.connections)
            {
                foreach(TcpClient connection in this.connections)
                {
                    connection.Dispose();
                }

                this.connections.Clear();
            }
        }

        public void Dispose()
        {
            this.disposeCancellation.Cancel();
            this.listener.Stop();
            this.Cut();
        }

        private async Task AcceptAsync()
        {
            try
            {
                while(true)
                {
                    _ = this.PassOnAsync(await this.listener.AcceptTcpClientAsync(this.disposeCancellation.Token));
                }
            }
            catch(Exception ex) when(ex is OperationCanceledException || ex is SocketException || ex is ObjectDisposedException)
            {
                // the test is over
            }
        }

        private async Task PassOnAsync(TcpClient caller)
        {
            using(caller)
            using(TcpClient gateway = new TcpClient())
            {
                lock(this.connections)
                {
                    this.connections.Add(caller);
                    this.connections.Add(gateway);
                }

                try
                {
                    await gateway.ConnectAsync(this.gatewayHost, GatewayPort, this.disposeCancellation.Token);
                    await Task.WhenAny(
                        caller.GetStream().CopyToAsync(gateway.GetStream(), this.disposeCancellation.Token),
                        gateway.GetStream().CopyToAsync(caller.GetStream(), this.disposeCancellation.Token));
                }
                catch(Exception ex) when(ex is OperationCanceledException || ex is SocketException || ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException)
                {
                    // the connection was cut
                }
            }
        }
    }
}
