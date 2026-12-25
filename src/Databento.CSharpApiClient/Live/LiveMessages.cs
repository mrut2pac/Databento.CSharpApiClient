using System;
using System.Globalization;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>Reads what the live gateway says only in the text of its system and error records.</summary>
    internal static class LiveMessages
    {
        private const string AcknowledgmentPrefix = "Subscription request ";
        private const string UnresolvedPrefix = "Failed to resolve symbol: ";

        /// <summary>The subscription's ID in an acknowledgment, such as <c>Subscription request 0 for trades data succeeded</c>, or <see langword="null"/>.</summary>
        public static int? AcknowledgedIdOf(string message)
        {
            if(message == null || !message.StartsWith(AcknowledgmentPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            int idEnd = message.IndexOf(' ', AcknowledgmentPrefix.Length);
            return idEnd > 0 && int.TryParse(message.AsSpan(AcknowledgmentPrefix.Length, idEnd - AcknowledgmentPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
        }

        /// <summary>The symbol in an error such as <c>Failed to resolve symbol: ESH7</c>, or <see langword="null"/>.</summary>
        public static string UnresolvedSymbolOf(string message)
        {
            return message != null && message.StartsWith(UnresolvedPrefix, StringComparison.Ordinal) ? message.Substring(UnresolvedPrefix.Length).Trim() : null;
        }

        /// <summary>Whether an end-of-interval record, such as <c>End of interval for bbo-1s</c>, is a schema's.</summary>
        public static bool IsEndOfInterval(string message, string schema)
        {
            return message != null && message.EndsWith(" " + schema, StringComparison.Ordinal);
        }
    }
}
