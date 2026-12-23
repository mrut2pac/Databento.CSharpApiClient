// Ignore Spelling: Databento Dbn Mbo ZZZZ

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Pins <see cref="SymbolMappingRecordDbn"/>, <see cref="SystemRecordDbn"/> and <see cref="ErrorRecordDbn"/> against DBN's v1 and v2/v3 layouts. The records are built by hand here, shaped like
    /// the ones the live gateway sends (its messages, record types and symbols), with every timestamp and id invented.
    /// </summary>
    [TestClass]
    public class LiveRecordDbnTests
    {
        private static readonly DateTime TsEvent = new DateTime(2026, 3, 4, 14, 30, 15, DateTimeKind.Utc).AddTicks(1234567);

        private static readonly DateTime MappingStart = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc);

        // =====================================================================
        // Symbol mapping
        // =====================================================================

        [TestMethod]
        public void SymbolMapping_V3ParentMapping_ReadsEveryField()
        {
            byte[] recordBytes = SymbolMappingV3(stypeIn: 4, "ES.FUT", stypeOut: 1, "ESZ6", Ns(MappingStart), ulong.MaxValue);

            SymbolMappingRecordDbn record = SymbolMappingRecordDbn.Read(recordBytes);

            Assert.AreEqual(RType.SymbolMapping, record.RecordType);
            Assert.AreEqual((ushort)1, record.PublisherId);
            Assert.AreEqual(5602u, record.InstrumentId);
            Assert.AreEqual(TsEvent, record.TsEventUtc);
            Assert.AreEqual(DbnSType.Parent, record.STypeIn);
            Assert.AreEqual("ES.FUT", record.STypeInSymbol);
            Assert.AreEqual(DbnSType.RawSymbol, record.STypeOut);
            Assert.AreEqual("ESZ6", record.STypeOutSymbol);
            Assert.AreEqual(MappingStart, record.StartUtc);
            Assert.IsNull(record.EndUtc, "u64::MAX is an open-ended mapping");
            Assert.IsNull(record.Symbol);
        }

        [TestMethod]
        public void SymbolMapping_V1Mapping_ReadsWithoutSymbolTypes()
        {
            DateTime end = MappingStart.AddDays(1);
            byte[] recordBytes = SymbolMappingV1("ESZ6", "ESZ6", Ns(MappingStart), Ns(end));

            SymbolMappingRecordDbn record = SymbolMappingRecordDbn.Read(recordBytes);

            Assert.AreEqual(5602u, record.InstrumentId);
            Assert.IsNull(record.STypeIn, "v1 has no symbol-type bytes");
            Assert.AreEqual("ESZ6", record.STypeInSymbol);
            Assert.IsNull(record.STypeOut, "v1 has no symbol-type bytes");
            Assert.AreEqual("ESZ6", record.STypeOutSymbol);
            Assert.AreEqual(MappingStart, record.StartUtc);
            Assert.AreEqual(end, record.EndUtc);
        }

        [TestMethod]
        [DataRow((byte)2)]
        [DataRow((byte)3)]
        public void SymbolMapping_WriteV2V3_WritesTheBytesItRead(byte version)
        {
            byte[] recordBytes = SymbolMappingV3(stypeIn: 4, "ES.FUT", stypeOut: 1, "ESZ6", Ns(MappingStart), ulong.MaxValue);

            CollectionAssert.AreEqual(recordBytes, Write(writer => SymbolMappingRecordDbn.Read(recordBytes).WriteToBytes(writer, version)));
        }

        [TestMethod]
        public void SymbolMapping_WriteV1_WritesTheBytesItRead()
        {
            byte[] recordBytes = SymbolMappingV1("ESZ6", "ESZ6", Ns(MappingStart), Ns(MappingStart.AddDays(1)));

            CollectionAssert.AreEqual(recordBytes, Write(writer => SymbolMappingRecordDbn.Read(recordBytes).WriteToBytes(writer, 1)));
        }

        [TestMethod]
        public void SymbolMapping_ReadFromBytesAfterTheHeader_ReadsTheRecord()
        {
            byte[] recordBytes = SymbolMappingV3(stypeIn: 1, "ESH7", stypeOut: 1, "ESH7", Ns(MappingStart), ulong.MaxValue);
            using BinaryReader reader = new BinaryReader(new MemoryStream(recordBytes));

            SymbolMappingRecordDbn record = SymbolMappingRecordDbn.ReadFromBytes(DbnRecordHeader.ReadFromBytes(reader), reader);

            Assert.AreEqual("ESH7", record.STypeInSymbol);
            Assert.AreEqual(DbnSType.RawSymbol, record.STypeIn);
            Assert.AreEqual(recordBytes.Length, reader.BaseStream.Position);
        }

        [TestMethod]
        public void SymbolMapping_SymbolTooLongForV1_IsRefused()
        {
            SymbolMappingRecordDbn record = new SymbolMappingRecordDbn
            {
                RecordType = RType.SymbolMapping,
                STypeInSymbol = new string('A', 22),
                STypeOutSymbol = "ESZ6",
            };

            Assert.ThrowsException<ArgumentException>(() => Write(writer => record.WriteToBytes(writer, 1)));
            Assert.AreEqual(176, Write(writer => record.WriteToBytes(writer, 3)).Length);
        }

        [TestMethod]
        public void SymbolMapping_TruncatedRecord_Throws()
        {
            byte[] recordBytes = SymbolMappingV3(stypeIn: 4, "ES.FUT", stypeOut: 1, "ESZ6", Ns(MappingStart), ulong.MaxValue);

            Assert.ThrowsException<InvalidDataException>(() => SymbolMappingRecordDbn.Read(recordBytes.AsSpan(0, 100)));
        }

        // =====================================================================
        // System
        // =====================================================================

        [TestMethod]
        public void System_V3SubscriptionAck_ReadsEveryField()
        {
            byte[] recordBytes = SystemV3("Subscription request 0 for trades data succeeded", 1);

            SystemRecordDbn record = SystemRecordDbn.Read(recordBytes);

            Assert.AreEqual(RType.System, record.RecordType);
            Assert.AreEqual((ushort)0, record.PublisherId);
            Assert.AreEqual(0u, record.InstrumentId);
            Assert.AreEqual(TsEvent, record.TsEventUtc);
            Assert.AreEqual("Subscription request 0 for trades data succeeded", record.Message);
            Assert.AreEqual(LiveSystemCode.SubscriptionAck, record.Code);
            Assert.IsFalse(record.IsHeartbeat);
            Assert.IsNull(record.Symbol);
        }

        [TestMethod]
        [DataRow("Heartbeat", (byte)0, true)]
        [DataRow("Heartbeat", (byte)255, true)]
        [DataRow("Finished trades replay", (byte)3, false)]
        [DataRow("End of interval for ohlcv-1s", (byte)4, false)]
        [DataRow("Something else", (byte)255, false)]
        [DataRow("Heartbeat lost", (byte)255, false)]
        [DataRow("Heartbeat", (byte)1, false)]
        [DataRow("Subscription request 0 for trades data succeeded", (byte)0, true)]
        [DataRow("Heartbeat", (byte)6, true)]
        [DataRow("Something else", (byte)6, false)]
        public void System_V3_IsHeartbeatByKnownCodeElseByExactMessage(string message, byte code, bool isHeartbeat)
        {
            SystemRecordDbn record = SystemRecordDbn.Read(SystemV3(message, code));

            Assert.AreEqual(isHeartbeat, record.IsHeartbeat);
            Assert.AreEqual(code == 255 ? null : (LiveSystemCode?)code, record.Code);
        }

        [TestMethod]
        public void System_V1Heartbeat_ReadsWithoutCode()
        {
            SystemRecordDbn record = SystemRecordDbn.Read(SystemV1("Heartbeat"));

            Assert.AreEqual("Heartbeat", record.Message);
            Assert.IsNull(record.Code, "v1 has no code byte");
            Assert.IsTrue(record.IsHeartbeat);
        }

        [TestMethod]
        [DataRow((byte)2)]
        [DataRow((byte)3)]
        public void System_WriteV2V3_WritesTheBytesItRead(byte version)
        {
            byte[] acknowledgmentBytes = SystemV3("Subscription request 0 for trades data succeeded", 1);
            byte[] unsetCodeBytes = SystemV3("Heartbeat", 255);

            CollectionAssert.AreEqual(acknowledgmentBytes, Write(writer => SystemRecordDbn.Read(acknowledgmentBytes).WriteToBytes(writer, version)));
            CollectionAssert.AreEqual(unsetCodeBytes, Write(writer => SystemRecordDbn.Read(unsetCodeBytes).WriteToBytes(writer, version)));
        }

        [TestMethod]
        public void System_WriteV1_WritesTheBytesItRead()
        {
            byte[] recordBytes = SystemV1("Heartbeat");

            CollectionAssert.AreEqual(recordBytes, Write(writer => SystemRecordDbn.Read(recordBytes).WriteToBytes(writer, 1)));
        }

        [TestMethod]
        public void System_MessageTooLongForItsLayout_IsRefused()
        {
            SystemRecordDbn v1Long = new SystemRecordDbn { RecordType = RType.System, Message = new string('m', 64) };
            SystemRecordDbn v3Long = new SystemRecordDbn { RecordType = RType.System, Message = new string('m', 303) };

            Assert.ThrowsException<ArgumentException>(() => Write(writer => v1Long.WriteToBytes(writer, 1)));
            Assert.AreEqual(320, Write(writer => v1Long.WriteToBytes(writer, 3)).Length);
            Assert.ThrowsException<ArgumentException>(() => Write(writer => v3Long.WriteToBytes(writer, 3)));
        }

        // =====================================================================
        // Error
        // =====================================================================

        [TestMethod]
        public void Error_V3NotAuthorized_ReadsEveryField()
        {
            byte[] recordBytes = ErrorV3("Not authorized for mbo schema", 255, 1);

            ErrorRecordDbn record = ErrorRecordDbn.Read(recordBytes);

            Assert.AreEqual(RType.Error, record.RecordType);
            Assert.AreEqual(0u, record.InstrumentId);
            Assert.AreEqual(TsEvent, record.TsEventUtc);
            Assert.AreEqual("Not authorized for mbo schema", record.Message);
            Assert.IsNull(record.Code, "the gateway leaves the code unset (255) for a missing license");
            Assert.AreEqual(true, record.IsLast);
            Assert.IsNull(record.Symbol);
        }

        [TestMethod]
        public void Error_V3SymbolResolutionFailed_ReadsCodeAndIsLast()
        {
            ErrorRecordDbn record = ErrorRecordDbn.Read(ErrorV3("Failed to resolve symbol: ZZZZ9", 4, 0));

            Assert.AreEqual("Failed to resolve symbol: ZZZZ9", record.Message);
            Assert.AreEqual(LiveErrorCode.SymbolResolutionFailed, record.Code);
            Assert.AreEqual(false, record.IsLast);
        }

        [TestMethod]
        public void Error_V1_ReadsWithoutCodeOrIsLast()
        {
            ErrorRecordDbn record = ErrorRecordDbn.Read(ErrorV1("Not authorized for mbo schema"));

            Assert.AreEqual("Not authorized for mbo schema", record.Message);
            Assert.IsNull(record.Code, "v1 has no code byte");
            Assert.IsNull(record.IsLast, "v1 has no is_last byte");
        }

        [TestMethod]
        [DataRow((byte)2)]
        [DataRow((byte)3)]
        public void Error_WriteV2V3_WritesTheBytesItRead(byte version)
        {
            byte[] notAuthorizedBytes = ErrorV3("Not authorized for mbo schema", 255, 1);
            byte[] unresolvedBytes = ErrorV3("Failed to resolve symbol: ZZZZ9", 4, 0);

            CollectionAssert.AreEqual(notAuthorizedBytes, Write(writer => ErrorRecordDbn.Read(notAuthorizedBytes).WriteToBytes(writer, version)));
            CollectionAssert.AreEqual(unresolvedBytes, Write(writer => ErrorRecordDbn.Read(unresolvedBytes).WriteToBytes(writer, version)));
        }

        [TestMethod]
        public void Error_WriteV1_WritesTheBytesItRead()
        {
            byte[] recordBytes = ErrorV1("Not authorized for mbo schema");

            CollectionAssert.AreEqual(recordBytes, Write(writer => ErrorRecordDbn.Read(recordBytes).WriteToBytes(writer, 1)));
        }

        [TestMethod]
        public void Error_MessageTooLongForItsLayout_IsRefused()
        {
            ErrorRecordDbn record = new ErrorRecordDbn { RecordType = RType.Error, Message = new string('e', 302) };

            Assert.ThrowsException<ArgumentException>(() => Write(writer => record.WriteToBytes(writer, 3)));
        }

        [TestMethod]
        public void Error_MessageTooLongForV1_IsRefused()
        {
            ErrorRecordDbn record = new ErrorRecordDbn { RecordType = RType.Error, Message = new string('e', 64) };

            Assert.ThrowsException<ArgumentException>(() => Write(writer => record.WriteToBytes(writer, 1)));
            Assert.AreEqual(320, Write(writer => record.WriteToBytes(writer, 3)).Length);
        }

        [TestMethod]
        public void Error_ReadFromBytesAfterTheHeader_ReadsTheRecord()
        {
            byte[] recordBytes = ErrorV3("Failed to resolve symbol: ZZZZ9", 4, 0);
            using BinaryReader reader = new BinaryReader(new MemoryStream(recordBytes));

            ErrorRecordDbn record = ErrorRecordDbn.ReadFromBytes(DbnRecordHeader.ReadFromBytes(reader), reader);

            Assert.AreEqual(LiveErrorCode.SymbolResolutionFailed, record.Code);
            Assert.AreEqual(recordBytes.Length, reader.BaseStream.Position);
        }

        // =====================================================================
        // All three
        // =====================================================================

        [TestMethod]
        public void Read_TruncatedRecord_Throws()
        {
            byte[] systemBytes = SystemV3("Heartbeat", 0);
            byte[] errorBytes = ErrorV3("Not authorized for mbo schema", 255, 1);
            byte[] systemV1Bytes = SystemV1("Heartbeat");

            Assert.ThrowsException<InvalidDataException>(() => SystemRecordDbn.Read(systemBytes.AsSpan(0, 200)));
            Assert.ThrowsException<InvalidDataException>(() => ErrorRecordDbn.Read(errorBytes.AsSpan(0, 319)));
            Assert.ThrowsException<InvalidDataException>(() => SystemRecordDbn.Read(systemV1Bytes.AsSpan(0, 60)));
        }

        [TestMethod]
        public void Read_LengthOfNeitherLayout_IsRefused()
        {
            // a length byte that gives neither the v1 nor the v2/v3 length, such as a corrupt one, is refused rather than read in the wrong layout
            byte[] mappingBytes = SymbolMappingV3(stypeIn: 4, "ES.FUT", stypeOut: 1, "ESZ6", Ns(MappingStart), ulong.MaxValue);
            byte[] systemBytes = SystemV3("Heartbeat", 0);
            byte[] errorBytes = ErrorV3("Not authorized for mbo schema", 255, 1);
            mappingBytes[0] = 120 / 4;
            systemBytes[0] = 200 / 4;
            errorBytes[0] = 200 / 4;

            Assert.ThrowsException<InvalidDataException>(() => SymbolMappingRecordDbn.Read(mappingBytes));
            Assert.ThrowsException<InvalidDataException>(() => SystemRecordDbn.Read(systemBytes));
            Assert.ThrowsException<InvalidDataException>(() => ErrorRecordDbn.Read(errorBytes));
        }

        [TestMethod]
        [DataRow((byte)0)]
        [DataRow((byte)4)]
        public void WriteToBytes_VersionOutsideOneToThree_IsRefused(byte version)
        {
            SymbolMappingRecordDbn mapping = new SymbolMappingRecordDbn { RecordType = RType.SymbolMapping };
            SystemRecordDbn system = new SystemRecordDbn { RecordType = RType.System };
            ErrorRecordDbn error = new ErrorRecordDbn { RecordType = RType.Error };

            Assert.ThrowsException<ArgumentOutOfRangeException>(() => Write(writer => mapping.WriteToBytes(writer, version)));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => Write(writer => system.WriteToBytes(writer, version)));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => Write(writer => error.WriteToBytes(writer, version)));
        }

        [TestMethod]
        public void WriteToBytes_NullWriter_Throws()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new SymbolMappingRecordDbn().WriteToBytes(null, 3));
            Assert.ThrowsException<ArgumentNullException>(() => new SystemRecordDbn().WriteToBytes(null, 3));
            Assert.ThrowsException<ArgumentNullException>(() => new ErrorRecordDbn().WriteToBytes(null, 3));
        }

        [TestMethod]
        public void Records_ThroughIRecord_ReportTheirHeader()
        {
            IRecord mapping = SymbolMappingRecordDbn.Read(SymbolMappingV3(stypeIn: 4, "ES.FUT", stypeOut: 1, "ESZ6", Ns(MappingStart), ulong.MaxValue));
            IRecord system = SystemRecordDbn.Read(SystemV3("Heartbeat", 0));
            IRecord error = ErrorRecordDbn.Read(ErrorV3("Not authorized for mbo schema", 255, 1));

            Assert.AreEqual(RType.SymbolMapping, mapping.RecordType);
            Assert.AreEqual(5602u, mapping.InstrumentId);
            Assert.AreEqual(TsEvent, mapping.TsEventUtc);
            Assert.AreEqual(RType.System, system.RecordType);
            Assert.AreEqual(TsEvent, system.TsEventUtc);
            Assert.AreEqual(RType.Error, error.RecordType);
            Assert.AreEqual(TsEvent, error.TsEventUtc);
        }

        // =====================================================================
        // Hand-built records, independent of the client's writer
        // =====================================================================

        private static byte[] SymbolMappingV3(byte stypeIn, string inSymbol, byte stypeOut, string outSymbol, ulong start, ulong end)
        {
            byte[] recordBytes = Header(176, RType.SymbolMapping, 1, 5602);
            recordBytes[16] = stypeIn;
            Ascii(recordBytes, 17, inSymbol);
            recordBytes[88] = stypeOut;
            Ascii(recordBytes, 89, outSymbol);
            BinaryPrimitives.WriteUInt64LittleEndian(recordBytes.AsSpan(160), start);
            BinaryPrimitives.WriteUInt64LittleEndian(recordBytes.AsSpan(168), end);
            return recordBytes;
        }

        private static byte[] SymbolMappingV1(string inSymbol, string outSymbol, ulong start, ulong end)
        {
            byte[] recordBytes = Header(80, RType.SymbolMapping, 1, 5602);
            Ascii(recordBytes, 16, inSymbol);
            Ascii(recordBytes, 38, outSymbol);
            BinaryPrimitives.WriteUInt64LittleEndian(recordBytes.AsSpan(64), start);
            BinaryPrimitives.WriteUInt64LittleEndian(recordBytes.AsSpan(72), end);
            return recordBytes;
        }

        private static byte[] SystemV3(string message, byte code)
        {
            byte[] recordBytes = Header(320, RType.System, 0, 0);
            Ascii(recordBytes, 16, message);
            recordBytes[319] = code;
            return recordBytes;
        }

        private static byte[] SystemV1(string message)
        {
            byte[] recordBytes = Header(80, RType.System, 0, 0);
            Ascii(recordBytes, 16, message);
            return recordBytes;
        }

        private static byte[] ErrorV3(string message, byte code, byte isLast)
        {
            byte[] recordBytes = Header(320, RType.Error, 0, 0);
            Ascii(recordBytes, 16, message);
            recordBytes[318] = code;
            recordBytes[319] = isLast;
            return recordBytes;
        }

        private static byte[] ErrorV1(string message)
        {
            byte[] recordBytes = Header(80, RType.Error, 0, 0);
            Ascii(recordBytes, 16, message);
            return recordBytes;
        }

        private static byte[] Header(int length, RType type, ushort publisherId, uint instrumentId)
        {
            byte[] recordBytes = new byte[length];
            recordBytes[0] = (byte)(length / 4);
            recordBytes[1] = (byte)type;
            BinaryPrimitives.WriteUInt16LittleEndian(recordBytes.AsSpan(2), publisherId);
            BinaryPrimitives.WriteUInt32LittleEndian(recordBytes.AsSpan(4), instrumentId);
            BinaryPrimitives.WriteUInt64LittleEndian(recordBytes.AsSpan(8), Ns(TsEvent));
            return recordBytes;
        }

        private static void Ascii(byte[] recordBytes, int offset, string text)
        {
            Encoding.ASCII.GetBytes(text).CopyTo(recordBytes, offset);
        }

        private static ulong Ns(DateTime utcTime)
        {
            return (ulong)(utcTime.Ticks - DateTime.UnixEpoch.Ticks) * 100UL;
        }

        private static byte[] Write(Action<BinaryWriter> writeFields)
        {
            using MemoryStream recordStream = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(recordStream))
            {
                writeFields(writer);
            }

            return recordStream.ToArray();
        }
    }
}
