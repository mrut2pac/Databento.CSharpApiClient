using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Json;

namespace Databento.CSharpApiClient.JsonSupport
{
    /// <summary>
    /// Reads Databento's JSON records from a stream as the client models them, for <see cref="DatabentoHistoricalJsonClient"/>'s responses and <see cref="JsonRecordReader"/>'s data alike.
    /// </summary>
    internal static class JsonRecordLines
    {
        /// <summary>
        /// Gets the options every JSON record, and every other response of the JSON client, is read with. Property names come from the models' <c>[JsonPropertyName]</c> attributes,
        /// and unknown properties are ignored.
        /// </summary>
        internal static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,

            // The Historical API serializes numeric fields as JSON strings when pretty_px=true
            // (e.g. "price":"4.000000000", "bid_px":"3.700000000"); read those into the numeric DTO
            // properties instead of throwing on the string token.
            NumberHandling = JsonNumberHandling.AllowReadingFromString,

            // a timestamp is ISO-8601 with pretty_ts, as the client requests it, and UNIX nanoseconds without, a batch job's default
            Converters = { new RecordTimestampConverter(), new NullableRecordTimestampConverter() },
        };

        /// <summary>
        /// Reads the records of <paramref name="jsonStream"/> one at a time and leaves it open. Newline-delimited JSON, the timeseries and batch encoding, is read one line at a time;
        /// a JSON array document (in UTF-8) one element at a time, as line 1. Blank lines are skipped, and so are records without a header unless <paramref name="requireHeader"/>.
        /// A line that doesn't parse, or a headerless record when one is required, is thrown as the exception <paramref name="createMalformedLineException"/> makes of the record's type name,
        /// the line number and the failure.
        /// </summary>
        internal static async IAsyncEnumerable<T> ReadAsync<T>(
            Stream jsonStream,
            Func<T, RecordHeaderJson> getHeader,
            bool requireHeader,
            Func<string, long, Exception, Exception> createMalformedLineException,
            [EnumeratorCancellation] CancellationToken cancellationToken)
            where T : class
        {
            if(!jsonStream.CanRead)
            {
                // as the StreamReader that read every stream before refused it
                throw new ArgumentException("Stream was not readable.", nameof(jsonStream));
            }

            // A JSON array document starts with '[', after a UTF-8 byte order mark if any; anything else is newline-delimited JSON
            // (the timeseries encoding). The first bytes are read to tell them apart, then read again with the rest.
            byte[] firstBytes = new byte[4];
            int firstBytesLength = 0;
            while(firstBytesLength < firstBytes.Length)
            {
                int bytesRead = await jsonStream.ReadAsync(firstBytes.AsMemory(firstBytesLength), cancellationToken).ConfigureAwait(false);
                if(bytesRead == 0)
                {
                    break;
                }

                firstBytesLength += bytesRead;
            }

            int contentStart = firstBytesLength >= 3 && firstBytes[0] == 0xEF && firstBytes[1] == 0xBB && firstBytes[2] == 0xBF ? 3 : 0;
            PrefixedStream prefixedStream = new PrefixedStream(firstBytes, firstBytesLength, jsonStream);
            if(contentStart < firstBytesLength && firstBytes[contentStart] == '[')
            {
                // read one record at a time as the array arrives, never the whole document at once
                await foreach(T record in ReadArrayAsync<T>(prefixedStream, createMalformedLineException, cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if(IsRecord(record, getHeader, requireHeader, 1, createMalformedLineException))
                    {
                        yield return record;
                    }
                }

                yield break;
            }

            using(StreamReader lineReader = new StreamReader(prefixedStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 64 * 1024, leaveOpen: true))
            {
                string line = await lineReader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                long lineNumber = 0;
                for(; line != null; line = await lineReader.ReadLineAsync(cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ++lineNumber;

                    // A blank separator line (e.g. a trailing newline) is legal in JSONL and carries
                    // no record. Any non-blank line is expected to be a complete record object.
                    if(string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    T record = ReadLine<T>(line, lineNumber, typeof(T).Name, createMalformedLineException);
                    if(IsRecord(record, getHeader, requireHeader, lineNumber, createMalformedLineException))
                    {
                        yield return record;
                    }
                }
            }
        }

        /// <summary>
        /// Reads a JSON array document's elements as they are read; a document that doesn't parse, or isn't one array,
        /// is thrown as the exception <paramref name="createMalformedLineException"/> makes of it, as line 1.
        /// </summary>
        private static async IAsyncEnumerable<T> ReadArrayAsync<T>(
            Stream jsonStream,
            Func<string, long, Exception, Exception> createMalformedLineException,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            IAsyncEnumerator<T> recordEnumerator = JsonSerializer.DeserializeAsyncEnumerable<T>(jsonStream, Options, cancellationToken).GetAsyncEnumerator(cancellationToken);
            try
            {
                while(true)
                {
                    try
                    {
                        if(!await recordEnumerator.MoveNextAsync().ConfigureAwait(false))
                        {
                            yield break;
                        }
                    }
                    catch(Exception ex) when(ex is JsonException or FormatException or OverflowException or NotSupportedException)
                    {
                        throw createMalformedLineException(typeof(T).Name, 1, ex);
                    }

                    yield return recordEnumerator.Current;
                }
            }
            finally
            {
                await recordEnumerator.DisposeAsync().ConfigureAwait(false);
            }
        }

        private static TValue ReadLine<TValue>(string line, long lineNumber, string recordType, Func<string, long, Exception, Exception> createMalformedLineException)
        {
            try
            {
                return JsonSerializer.Deserialize<TValue>(line, Options);
            }
            catch(Exception ex) when(ex is JsonException or FormatException or OverflowException or NotSupportedException)
            {
                // A record that fails to parse is a real error, not "no data": swallowing it once returned zero rows for responses
                // that contained data. A custom converter may throw Format/Overflow rather than JsonException.
                throw createMalformedLineException(recordType, lineNumber, ex);
            }
        }

        // a record has a header; JSON without one (null, or an object of another kind) is skipped, or refused when a record is required
        private static bool IsRecord<T>(T record, Func<T, RecordHeaderJson> getHeader, bool requireHeader, long lineNumber, Func<string, long, Exception, Exception> createMalformedLineException)
            where T : class
        {
            if(record != null && getHeader(record) != null)
            {
                return true;
            }

            if(requireHeader)
            {
                throw createMalformedLineException(typeof(T).Name, lineNumber, new JsonException("The JSON has no record header (\"hd\")."));
            }

            return false;
        }
    }
}
