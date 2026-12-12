using System;

namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// Reads the values a record class holds for "undefined" as <see langword="null"/>, for the record interfaces.
    /// </summary>
    internal static class UndefinedValues
    {
        public static double? Price(double price)
        {
            return double.IsNaN(price) ? null : price;
        }

        public static double? Price(double? price)
        {
            return price.HasValue ? Price(price.Value) : null;
        }

        public static DateTime? Timestamp(DateTime timestamp)
        {
            return timestamp == DateTime.MinValue ? null : timestamp;
        }

        public static DateTime? Timestamp(DateTime? timestamp)
        {
            return timestamp.HasValue ? Timestamp(timestamp.Value) : null;
        }

        public static long? Quantity(long quantity)
        {
            return quantity == long.MaxValue || quantity == int.MaxValue ? null : quantity;
        }

        // DBN pads an unset text field with NULs, which the decoders read as an empty string
        public static string Text(string text)
        {
            return string.IsNullOrEmpty(text) ? null : text;
        }

        // a character code the JSON encoding sends as a one-letter string
        public static char? Character(string code)
        {
            return string.IsNullOrEmpty(code) ? null : code[0];
        }

        public static char? Character(char? code)
        {
            return code == '\0' ? null : code;
        }

        public static char CharacterOrNul(string code)
        {
            return string.IsNullOrEmpty(code) ? '\0' : code[0];
        }

        // a status flag the JSON encoding sends as "Y", "N" or "~" (not available), read as the DBN record reads its byte
        public static bool? Flag(string flag)
        {
            return flag switch
            {
                "Y" => true,
                "N" => false,
                _ => null,
            };
        }
    }
}
