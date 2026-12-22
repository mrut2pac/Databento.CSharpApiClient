using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Builds live gateway streams for the decoder's tests: metadata shaped like the gateway's (no schema, no input symbology, instrument IDs out, no mappings), then the given records.
    /// Every value is invented; only the record types and lengths mirror what the gateway sends.
    /// </summary>
    internal static class LiveStreamBuilder
    {
        /// <summary>An invented session start.</summary>
        internal static readonly DateTimeOffset SessionStart = new DateTimeOffset(2026, 3, 2, 14, 30, 0, TimeSpan.Zero);

        internal static DbnMetadata Metadata(byte dbnVersion)
        {
            return new DbnMetadata
            {
                Version = dbnVersion,
                Dataset = "GLBX.MDP3",
                Schema = (DbnSchema)0xFFFF,
                Start = SessionStart,
                STypeIn = DbnSType.Null,
                STypeOut = DbnSType.InstrumentId,
            };
        }

        /// <summary>The gateway's metadata in the given DBN version, then the records' bytes as they are.</summary>
        internal static byte[] Build(byte dbnVersion, params byte[][] records)
        {
            using(MemoryStream stream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(stream))
            {
                Metadata(dbnVersion).WriteToBinaryWriter(writer);
                foreach(byte[] record in records)
                {
                    writer.Write(record);
                }

                writer.Flush();
                return stream.ToArray();
            }
        }

        /// <summary>A record of the given type and length: its header, then a zeroed body.</summary>
        internal static byte[] Raw(RType recordType, int length, uint instrumentId)
        {
            byte[] record = new byte[length];
            record[0] = (byte)(length / 4);
            record[1] = (byte)recordType;
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), instrumentId);
            BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(8), 1_772_461_800_000_000_123UL);
            return record;
        }

        /// <summary>A trade on the instrument: the 48-byte record with a zeroed body.</summary>
        internal static byte[] Trade(uint instrumentId)
        {
            return Raw(RType.Mbp0, 48, instrumentId);
        }

        /// <summary>
        /// A record with its own event time and, for the types that have one, receive time, at the offset DBN gives it: 32 for trades, bbo and mbp-1, 40 for mbo, 16 for definitions.
        /// </summary>
        internal static byte[] Timed(RType recordType, int length, uint instrumentId, DateTimeOffset tsEvent, DateTimeOffset? tsReceived = null, int receivedOffset = 32)
        {
            byte[] record = Raw(recordType, length, instrumentId);
            BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(8), Nanoseconds(tsEvent));
            if(tsReceived.HasValue)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(receivedOffset), Nanoseconds(tsReceived.Value));
            }

            return record;
        }

        /// <summary>A trade at a time, received a millisecond later unless told otherwise, with a sequence that tells it from the others.</summary>
        internal static byte[] Trade(uint instrumentId, DateTimeOffset tsEvent, uint sequence, double receivedAfterMilliseconds = 1)
        {
            byte[] record = Timed(RType.Mbp0, 48, instrumentId, tsEvent, tsEvent.AddMilliseconds(receivedAfterMilliseconds));
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(44), sequence);
            return record;
        }

        internal static ulong Nanoseconds(DateTimeOffset time)
        {
            return (ulong)(time - DateTimeOffset.UnixEpoch).Ticks * 100;
        }

        internal static byte[] Mapping(byte dbnVersion, uint instrumentId, DbnSType stypeIn, string inputSymbol, string rawSymbol)
        {
            SymbolMappingRecordDbn mapping = LiveSymbolMapTests.Mapping(instrumentId, stypeIn, inputSymbol, rawSymbol);
            mapping.TsEventUtc = SessionStart.UtcDateTime;
            return Write(writer => mapping.WriteToBytes(writer, dbnVersion));
        }

        internal static byte[] System(byte dbnVersion, LiveSystemCode code, string message)
        {
            SystemRecordDbn record = new SystemRecordDbn { RecordType = RType.System, TsEventUtc = SessionStart.UtcDateTime, Code = code, Message = message };
            return Write(writer => record.WriteToBytes(writer, dbnVersion));
        }

        internal static byte[] Error(byte dbnVersion, string message, LiveErrorCode? code = null, bool isLast = false)
        {
            ErrorRecordDbn record = new ErrorRecordDbn
            {
                RecordType = RType.Error,
                TsEventUtc = SessionStart.UtcDateTime,
                Message = message,
                Code = code,
                IsLast = isLast,
            };
            return Write(writer => record.WriteToBytes(writer, dbnVersion));
        }

        internal static int RecordsStart(byte[] stream)
        {
            return 8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(4));
        }

        internal static byte[] Concat(params byte[][] parts)
        {
            return parts.SelectMany(part => part).ToArray();
        }

        private static byte[] Write(Action<BinaryWriter> write)
        {
            using(MemoryStream stream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(stream))
            {
                write(writer);
                writer.Flush();
                return stream.ToArray();
            }
        }
    }
}
