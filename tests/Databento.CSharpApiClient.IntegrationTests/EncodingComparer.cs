using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace Databento.CSharpApiClient.IntegrationTests
{
    /// <summary>
    /// Compares records decoded from the DBN binary encoding with the JSON encoding of the same request, property by property. A misread binary layout yields plausible-looking values,
    /// and the JSON encoding reads fields by name and shares no layout code with the binary decoders, so agreement on every shared property pins the layout.
    /// A property only one model has is reported too, so a field the DBN decoder doesn't read shows up.
    /// </summary>
    internal static class EncodingComparer
    {
        /// <summary>Properties that legitimately exist on one side only, as <c>Model.Property</c> (<c>*.Property</c> for every model).</summary>
        private static readonly HashSet<string> OneSided = new HashSet<string>(StringComparer.Ordinal)
        {
            // JSON-only: the request's own symbol (map_symbols) and ts_out, which the client never requests
            "*.Symbol",
            "*.TsOutUtc",
        };

        /// <summary>DBN property names that differ from the JSON model's name for the same field.</summary>
        private static readonly Dictionary<string, string> JsonNameOf = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ImbalanceRecordDbn.ContBookClrPrice"] = "ContinuousBookClearingPrice",
            ["ImbalanceRecordDbn.AuctInterestClrPrice"] = "AuctionInterestClearingPrice",
            ["ImbalanceRecordDbn.IndMatchPrice"] = "IndicativeMatchPrice",
        };

        /// <summary>
        /// Returns every disagreement between the two encodings of the same records; empty when they agree.
        /// </summary>
        /// <param name="dbnRecords">Records decoded from DBN.</param>
        /// <param name="jsonRecords">The same request's records decoded from JSON.</param>
        /// <param name="ignored">Further properties to skip, by JSON name, e.g. fields one DBN layout doesn't carry.</param>
        public static IReadOnlyList<string> Compare(IList dbnRecords, IList jsonRecords, params string[] ignored)
        {
            List<string> problems = new List<string>();
            if(dbnRecords.Count != jsonRecords.Count)
            {
                problems.Add($"record count: DBN {dbnRecords.Count}, JSON {jsonRecords.Count}");
                return problems;
            }

            for(int i = 0; i < dbnRecords.Count; ++i)
            {
                CompareObjects(dbnRecords[i], jsonRecords[i], $"[{i}]", new HashSet<string>(ignored, StringComparer.Ordinal), problems);
            }

            // one line per kind of disagreement is enough to act on
            return problems.GroupBy(p => p.Substring(p.IndexOf(' ') + 1)).Select(g => g.First()).ToArray();
        }

        private static void CompareObjects(object dbnRecord, object jsonRecord, string path, HashSet<string> ignored, List<string> problems)
        {
            Dictionary<string, (object Value, Type Type)> dbnValues = Flatten(dbnRecord, isDbn: true);
            Dictionary<string, (object Value, Type Type)> jsonValues = Flatten(jsonRecord, isDbn: false);
            string dbnModel = dbnRecord.GetType().Name;
            string jsonModel = jsonRecord.GetType().Name;

            foreach(string name in dbnValues.Keys.Union(jsonValues.Keys).Where(n => !ignored.Contains(n)))
            {
                bool isInDbn = dbnValues.TryGetValue(name, out (object Value, Type Type) dbnField);
                bool isInJson = jsonValues.TryGetValue(name, out (object Value, Type Type) jsonField);
                if(!isInDbn || !isInJson)
                {
                    string model = isInDbn ? jsonModel : dbnModel;
                    if(!OneSided.Contains("*." + name) && !OneSided.Contains(model + "." + name))
                    {
                        problems.Add($"{path} {(isInDbn ? jsonModel : dbnModel)} has no {name}, which {(isInDbn ? dbnModel : jsonModel)} has");
                    }

                    continue;
                }

                if(dbnField.Value is IList dbnList && jsonField.Value is IList jsonList)
                {
                    if(dbnList.Count != jsonList.Count)
                    {
                        problems.Add($"{path} {name}: DBN has {dbnList.Count} items, JSON {jsonList.Count}");
                        continue;
                    }

                    for(int k = 0; k < dbnList.Count; ++k)
                    {
                        CompareObjects(dbnList[k], jsonList[k], $"{path}.{name}[{k}]", ignored, problems);
                    }

                    continue;
                }

                if(!SameValue(dbnField.Value, jsonField.Value))
                {
                    problems.Add($"{path} {dbnModel}.{name} = {Show(dbnField.Value)} but {jsonModel}.{name} = {Show(jsonField.Value)}");
                }
            }
        }

        // A record's comparable values by JSON property name: the JSON header is lifted to the top level as DBN has it,
        // and a single book level is lifted the same way, since some models keep it in a one-element array or a Level object
        private static Dictionary<string, (object Value, Type Type)> Flatten(object record, bool isDbn)
        {
            Dictionary<string, (object Value, Type Type)> values = new Dictionary<string, (object Value, Type Type)>(StringComparer.Ordinal);
            foreach(PropertyInfo property in record.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if(property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<ObsoleteAttribute>() != null)
                {
                    continue;
                }

                object value = property.GetValue(record);
                string name = isDbn && JsonNameOf.TryGetValue(record.GetType().Name + "." + property.Name, out string alias) ? alias : property.Name;

                bool liftHeader = name == "Header";
                bool liftLevel = name == "Level" && value != null && IsModel(property.PropertyType);
                bool liftLevels = name == "Levels" && value is IList list && list.Count == 1 && !LevelsStayAList(record);
                if(liftHeader || liftLevel || liftLevels)
                {
                    object liftedValue = liftLevels ? ((IList)value)[0] : value;
                    if(liftedValue != null)
                    {
                        foreach(KeyValuePair<string, (object Value, Type Type)> lifted in Flatten(liftedValue, isDbn))
                        {
                            values[lifted.Key] = lifted.Value;
                        }
                    }

                    continue;
                }

                // JSON computed conveniences over Levels (e.g. Level1) are not fields
                if(!isDbn && property.GetCustomAttribute<System.Text.Json.Serialization.JsonPropertyNameAttribute>() == null && property.Name != "Header")
                {
                    continue;
                }

                values[name] = (value, property.PropertyType);
            }

            return values;
        }

        // mbp-10 keeps its ten levels as a list in both models; every other schema has one level, lifted to the top
        private static bool LevelsStayAList(object record) => record.GetType().Name.StartsWith("Mbp10", StringComparison.Ordinal);

        private static bool IsModel(Type type) => type.IsClass && type != typeof(string);

        private static bool SameValue(object dbnValue, object jsonValue)
        {
            // a status flag the JSON encoding sends as "Y", "N" or "~" (not available); the DBN model's bool? reads "~" as null
            if(jsonValue is string yesNo && (dbnValue is bool || (dbnValue == null && yesNo == "~")))
            {
                return dbnValue is bool flag ? yesNo == (flag ? "Y" : "N") : true;
            }

            if(dbnValue == null || jsonValue == null)
            {
                return IsUnset(dbnValue) && IsUnset(jsonValue);
            }

            if(dbnValue is double || dbnValue is float || jsonValue is double || jsonValue is float)
            {
                double dbnNumber = Convert.ToDouble(dbnValue, CultureInfo.InvariantCulture);
                double jsonNumber = Convert.ToDouble(jsonValue, CultureInfo.InvariantCulture);
                return (double.IsNaN(dbnNumber) && double.IsNaN(jsonNumber)) || Math.Abs(dbnNumber - jsonNumber) <= 1e-9 * Math.Max(1.0, Math.Abs(dbnNumber));
            }

            if(dbnValue is DateTime || dbnValue is DateTimeOffset || jsonValue is DateTime || jsonValue is DateTimeOffset)
            {
                return ToUtc(dbnValue) == ToUtc(jsonValue);
            }

            // a character code: a char, a one-letter string, or an enum whose value is the character
            if(IsCharLike(dbnValue) || IsCharLike(jsonValue))
            {
                return CharOf(dbnValue) == CharOf(jsonValue);
            }

            if(dbnValue is Enum || jsonValue is Enum || IsNumber(dbnValue) || IsNumber(jsonValue))
            {
                return Convert.ToDecimal(dbnValue, CultureInfo.InvariantCulture) == Convert.ToDecimal(jsonValue, CultureInfo.InvariantCulture);
            }

            return Equals(dbnValue, jsonValue);
        }

        private static bool IsUnset(object value) => value == null || (value is string s && s.Length == 0);

        private static bool IsNumber(object value) => value is byte || value is sbyte || value is short || value is ushort || value is int
            || value is uint || value is long || value is ulong || value is decimal;

        private static bool IsCharLike(object value) => value is char || (value is string s && s.Length == 1);

        private static string CharOf(object value)
        {
            switch(value)
            {
                case char c:
                    return c.ToString();
                case string s:
                    return s;
                case Enum e:
                    return ((char)Convert.ToInt32(e, CultureInfo.InvariantCulture)).ToString();
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        private static DateTime? ToUtc(object value) => value switch
        {
            DateTime dt => dt.Kind == DateTimeKind.Local ? dt.ToUniversalTime() : DateTime.SpecifyKind(dt, DateTimeKind.Utc),
            DateTimeOffset dto => dto.UtcDateTime,
            _ => null,
        };

        private static string Show(object value) => value switch
        {
            null => "null",
            string s => "\"" + s + "\"",
            DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
    }
}
