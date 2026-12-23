using System;
using System.Text.Json;
using System.Text.Json.Serialization;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient.JsonSupport
{
    internal sealed class OrderBookActionConverter : JsonConverter<OrderBookAction>
    {
        public override OrderBookAction Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if(reader.TokenType == JsonTokenType.Null)
            {
                return OrderBookAction.Unknown;
            }

            // Most encodings send the action as a single-character string ("A", "T", ...), but some emit
            // the raw character code as a JSON integer — map that back to its char before matching.
            char actionCode;
            if(reader.TokenType == JsonTokenType.Number)
            {
                actionCode = (char)reader.GetInt64();
            }
            else
            {
                string actionText = reader.GetString();
                if(string.IsNullOrEmpty(actionText))
                {
                    return OrderBookAction.Unknown;
                }

                actionCode = actionText[0];
            }

            switch(actionCode)
            {
                case 'A': return OrderBookAction.Add;
                case 'M': return OrderBookAction.Modify;
                case 'R': return OrderBookAction.Clear;
                case 'F': return OrderBookAction.Fill;
                case 'T': return OrderBookAction.Trade;
                case 'C': return OrderBookAction.Cancel;
                case 'N': return OrderBookAction.None;
                default: return OrderBookAction.Unknown;
            }
        }

        public override void Write(Utf8JsonWriter writer, OrderBookAction value, JsonSerializerOptions options)
            => writer.WriteStringValue(((char)value).ToString());
    }
}
