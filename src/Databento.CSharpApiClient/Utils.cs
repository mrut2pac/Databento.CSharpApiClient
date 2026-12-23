using System;
using System.Globalization;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient
{
    internal class Utils
    {
        /// <summary>
        /// Writes a time as the historical API takes it: UTC, to the second.
        /// </summary>
        public static string ToApiTimestamp(DateTimeOffset timestamp)
        {
            return timestamp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Copies records into a new array of an interface they implement: casting the array instead would leave an array that throws <see cref="ArrayTypeMismatchException"/> when another
        /// implementation is stored in it
        /// </summary>
        public static TInterface[] AsInterfaces<TRecord, TInterface>(TRecord[] records)
            where TRecord : class, TInterface
        {
            TInterface[] interfaceRecords = new TInterface[records.Length];
            Array.Copy(records, interfaceRecords, records.Length);
            return interfaceRecords;
        }

        public static DateTime ParseUnixNs(string nanosecondsText)
        {
            if(string.IsNullOrWhiteSpace(nanosecondsText))
            {
                return DateTime.MinValue;
            }

            ulong unixNanoseconds;
            if(!ulong.TryParse(nanosecondsText, out unixNanoseconds))
            {
                return DateTime.MinValue;
            }

            return FromUnixNs(unixNanoseconds).UtcDateTime;
        }

        public static DateTimeOffset FromUnixNs(ulong unixNanoseconds)
        {
            if(unixNanoseconds == 0UL || unixNanoseconds == DatabentoConstants.UndefinedTimestamp)
            {
                return DateTimeOffset.MinValue;
            }

            // 1 tick = 100 ns, so converting via ticks preserves precision down to 100 ns
            // (DateTime's resolution) instead of truncating to whole milliseconds. The remaining
            // sub-100ns nanosecond detail cannot be represented by DateTime and is dropped.
            long ticks = (long)(unixNanoseconds / 100UL);
            return DateTimeOffset.UnixEpoch.AddTicks(ticks);
        }

        public static double ParseNanoPrice(string nanoPriceText)
        {
            if(string.IsNullOrWhiteSpace(nanoPriceText))
            {
                return double.NaN;
            }

            // Integer nano format, e.g. "39943000000" → 39.943
            long nanoPrice;
            if(long.TryParse(nanoPriceText, out nanoPrice))
            {
                return NanoToDouble(nanoPrice);
            }

            // Decimal-formatted price string, e.g. "399.430000000" (already human-readable)
            double price;
            if(double.TryParse(nanoPriceText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out price))
            {
                return price;
            }

            return double.NaN;
        }

        public static double NanoToDouble(long nanoPrice)
        {
            if(nanoPrice == long.MinValue || nanoPrice == DatabentoConstants.UndefinedPrice)
            {
                return double.NaN;
            }

            return nanoPrice / 1e9;
        }

        public static long DoubleToNano(double price)
        {
            // Round to nearest rather than truncating toward zero, so a value reconstructed from a
            // prior NanoToDouble (e.g. 4.0099999999) maps back to the intended fixed-point nano value.
            return (long)Math.Round(price * 1e9, MidpointRounding.AwayFromZero);
        }

        public static TradeAggressor ParseTradeAggressor(string text)
        {
            if(string.IsNullOrEmpty(text))
            {
                return TradeAggressor.None;
            }

            if(text[0] == 'A')
            {
                return TradeAggressor.Seller;
            }
            else if(text[0] == 'B')
            {
                return TradeAggressor.Buyer;
            }
            else
            {
                return TradeAggressor.None;
            }
        }

        internal static TradeAggressor ReadSide(byte side)
        {
            switch((char)side)
            {
                case 'A': return TradeAggressor.Seller;
                case 'B': return TradeAggressor.Buyer;
                default:  return TradeAggressor.None;
            }
        }

        public static MessageInfoBits ParseFlags(string text)
        {
            if(string.IsNullOrEmpty(text) || !byte.TryParse(text, out byte value))
            {
                return MessageInfoBits.None;
            }

            return (MessageInfoBits)value;
        }
    }
}
