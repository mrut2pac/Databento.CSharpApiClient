using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A call of a feed's caller, which <see cref="QuoteLoop"/> carries out in its turn.
    /// </summary>
    internal sealed class QuoteRequest
    {
        /// <summary>
        /// Gets what is asked for.
        /// </summary>
        public QuoteRequestType RequestType { get; init; }

        /// <summary>
        /// Gets the dataset to connect to.
        /// </summary>
        public string Dataset { get; init; }

        /// <summary>
        /// Gets the symbol to subscribe or unsubscribe.
        /// </summary>
        public QuoteSymbol Symbol { get; init; }

        /// <summary>
        /// Gets what cancels a connection being made.
        /// </summary>
        public CancellationToken CancellationToken { get; init; }

        /// <summary>
        /// Gets the call's outcome. A caller that stops waiting cancels it, which the loop finds when it takes the request or completes it.
        /// </summary>
        public TaskCompletionSource Completion { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>
    /// What a <see cref="QuoteRequest"/> asks for.
    /// </summary>
    internal enum QuoteRequestType
    {
        Connect = 0,
        Reconnect = 1,
        Subscribe = 2,
        Unsubscribe = 3,
    }
}
