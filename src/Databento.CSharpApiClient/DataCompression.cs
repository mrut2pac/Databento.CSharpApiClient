using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// The compression Databento applies to the data it sends.
    /// </summary>
    public enum DataCompression
    {
        /// <summary>
        /// Not compressed by Databento.
        /// </summary>
        None = 0,

        /// <summary>
        /// Zstandard-compressed by Databento, and decompressed by the client.
        /// </summary>
        Zstd = 1,
    }

    /// <summary>
    /// The API's own names of the <see cref="DataCompression"/> values.
    /// </summary>
    internal static class DataCompressionValues
    {
        /// <summary>
        /// Gives the value's name as the API's <c>compression</c> parameter takes it.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="compression"/> is not a <see cref="DataCompression"/>.</exception>
        public static string ToApiValue(this DataCompression compression, string paramName)
        {
            return compression switch
            {
                DataCompression.None => "none",
                DataCompression.Zstd => "zstd",
                _ => throw new ArgumentOutOfRangeException(paramName, compression, "Compression is not a DataCompression."),
            };
        }
    }
}
