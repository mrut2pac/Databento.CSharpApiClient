using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// How the live decoder reads a gateway's stream: the metadata, then records of every type mixed, each dispatched by its rtype and each data record given its contract's raw symbol from
    /// the symbol-mapping records before it. Streams are invented by <see cref="LiveStreamBuilder"/>.
    /// </summary>
    [TestClass]
    public class LiveDbnDecoderTests
    {
        [TestMethod]
        public async Task Metadata_IsReadFirst()
        {
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(new MemoryStream(LiveStreamBuilder.Build(3))))
            {
                DbnMetadata metadata = await decoder.ReadMetadataAsync(CancellationToken.None);

                Assert.AreEqual((byte)3, metadata.Version);
                Assert.AreEqual(DbnSType.InstrumentId, metadata.STypeOut);
                Assert.AreEqual("GLBX.MDP3", metadata.Dataset);
                Assert.IsNull(await decoder.NextRecordAsync(CancellationToken.None));
            }
        }

        [TestMethod]
        public async Task NextBeforeMetadata_Throws()
        {
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(new MemoryStream(LiveStreamBuilder.Build(3))))
            {
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await decoder.NextRecordAsync(CancellationToken.None));
            }
        }

        [TestMethod]
        public async Task MetadataTwice_Throws()
        {
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(new MemoryStream(LiveStreamBuilder.Build(3))))
            {
                await decoder.ReadMetadataAsync(CancellationToken.None);

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => decoder.ReadMetadataAsync(CancellationToken.None));
            }
        }

        [DataTestMethod]
        [DataRow((byte)0x00, 48, typeof(TradeRecordDbn))]
        [DataRow((byte)0x01, 80, typeof(Mbp1RecordDbn))]
        [DataRow((byte)0x0A, 368, typeof(Mbp10RecordDbn))]
        [DataRow((byte)0xA0, 56, typeof(MboRecordDbn))]
        [DataRow((byte)0x12, 40, typeof(StatusRecordDbn))]
        [DataRow((byte)0x13, 520, typeof(DefinitionRecordDbn))]
        [DataRow((byte)0x14, 112, typeof(ImbalanceRecordDbn))]
        [DataRow((byte)0x18, 80, typeof(StatisticsRecordDbn))]
        [DataRow((byte)0x20, 56, typeof(OhlcvRecordDbn))]
        [DataRow((byte)0x21, 56, typeof(OhlcvRecordDbn))]
        [DataRow((byte)0x22, 56, typeof(OhlcvRecordDbn))]
        [DataRow((byte)0x23, 56, typeof(OhlcvRecordDbn))]
        [DataRow((byte)0x24, 56, typeof(OhlcvRecordDbn))]
        [DataRow((byte)0xB1, 80, typeof(Cmbp1RecordDbn))]
        [DataRow((byte)0xC0, 80, typeof(CbboRecordDbn))]
        [DataRow((byte)0xC1, 80, typeof(CbboRecordDbn))]
        [DataRow((byte)0xC2, 80, typeof(TcbboRecordDbn))]
        [DataRow((byte)0xC3, 80, typeof(BboRecordDbn))]
        [DataRow((byte)0xC4, 80, typeof(BboRecordDbn))]
        [DataRow((byte)0xC5, 80, typeof(TbboRecordDbn))]
        [DataRow((byte)0x15, 320, typeof(ErrorRecordDbn))]
        [DataRow((byte)0x16, 176, typeof(SymbolMappingRecordDbn))]
        [DataRow((byte)0x17, 320, typeof(SystemRecordDbn))]
        public async Task EachRType_DecodesAsItsRecord(byte rtype, int length, Type expected)
        {
            byte[] record = LiveStreamBuilder.Raw((RType)rtype, length, 7);
            if(expected == typeof(CbboRecordDbn))
            {
                // the CBBO reader checks the side, at offset 29: 'N', no side
                record[29] = (byte)'N';
            }

            byte[] stream = LiveStreamBuilder.Build(3, record);

            List<IRecord> records = await ReadAllAsync(stream);

            Assert.AreEqual(1, records.Count);
            Assert.IsInstanceOfType(records[0], expected);
            Assert.AreEqual((RType)rtype, records[0].RecordType);
            Assert.AreEqual(7u, records[0].InstrumentId);
        }

        [TestMethod]
        public async Task Mixed_DecodesInOrder_ThenNullAtEnd()
        {
            byte[] stream = LiveStreamBuilder.Build(
                3,
                LiveStreamBuilder.Mapping(3, 1, DbnSType.RawSymbol, "ESH7", "ESH7"),
                LiveStreamBuilder.System(3, LiveSystemCode.SubscriptionAck, "Subscription request 0 for trades data succeeded"),
                LiveStreamBuilder.Trade(1),
                LiveStreamBuilder.Raw(RType.Statistics, 80, 1),
                LiveStreamBuilder.Raw(RType.InstrumentDef, 520, 1),
                LiveStreamBuilder.Raw(RType.Ohlcv1S, 56, 1),
                LiveStreamBuilder.System(3, LiveSystemCode.Heartbeat, "Heartbeat"));

            List<IRecord> records = await ReadAllAsync(stream);

            Type[] expected =
            {
                typeof(SymbolMappingRecordDbn), typeof(SystemRecordDbn), typeof(TradeRecordDbn), typeof(StatisticsRecordDbn), typeof(DefinitionRecordDbn), typeof(OhlcvRecordDbn),
                typeof(SystemRecordDbn),
            };
            CollectionAssert.AreEqual(expected, records.Select(record => record.GetType()).ToArray());
            Assert.AreEqual(LiveSystemCode.SubscriptionAck, ((SystemRecordDbn)records[1]).Code);
            Assert.IsTrue(((SystemRecordDbn)records[6]).IsHeartbeat);
            Assert.IsTrue(records.Skip(2).Take(4).All(record => record.Symbol == "ESH7"));
        }

        [TestMethod]
        public async Task RType01_ByDefault_IsMbp1()
        {
            List<IRecord> records = await ReadAllAsync(LiveStreamBuilder.Build(3, LiveStreamBuilder.Raw(RType.Mbp1, 80, 1)));

            Assert.IsInstanceOfType(records.Single(), typeof(Mbp1RecordDbn));
        }

        [TestMethod]
        public async Task RType01_WhenMbp1RecordsAreTbbo_IsTbbo()
        {
            List<IRecord> records = await ReadAllAsync(LiveStreamBuilder.Build(3, LiveStreamBuilder.Raw(RType.Mbp1, 80, 1)), mbp1RecordsAreTbbo: true);

            Assert.IsInstanceOfType(records.Single(), typeof(TbboRecordDbn));
            Assert.AreEqual(RType.Mbp1, records.Single().RecordType);
        }

        [TestMethod]
        public async Task RType01_SwitchedBetweenReads_FollowsTheSwitch()
        {
            byte[] stream = LiveStreamBuilder.Build(3, LiveStreamBuilder.Raw(RType.Mbp1, 80, 1), LiveStreamBuilder.Raw(RType.Mbp1, 80, 1));
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(new MemoryStream(stream)))
            {
                await decoder.ReadMetadataAsync(CancellationToken.None);

                IRecord first = await decoder.NextRecordAsync(CancellationToken.None);
                decoder.Mbp1RecordsAreTbbo = true;
                IRecord second = await decoder.NextRecordAsync(CancellationToken.None);

                Assert.IsInstanceOfType(first, typeof(Mbp1RecordDbn));
                Assert.IsInstanceOfType(second, typeof(TbboRecordDbn));
            }
        }

        [TestMethod]
        public async Task ParentMapping_EachContractsRecordsCarryTheirRawSymbol()
        {
            byte[] stream = LiveStreamBuilder.Build(
                3,
                LiveStreamBuilder.Mapping(3, 1, DbnSType.Parent, "ES.FUT", "ESH7"),
                LiveStreamBuilder.Mapping(3, 2, DbnSType.Parent, "ES.FUT", "ESM7"),
                LiveStreamBuilder.Trade(1),
                LiveStreamBuilder.Trade(2),
                LiveStreamBuilder.Trade(1));

            List<IRecord> records = await ReadAllAsync(stream);

            CollectionAssert.AreEqual(new[] { "ESH7", "ESM7", "ESH7" }, records.Skip(2).Select(record => record.Symbol).ToArray());
        }

        [TestMethod]
        public async Task MappingArrivesMidStream_LaterRecordsTakeIt()
        {
            byte[] stream = LiveStreamBuilder.Build(
                3,
                LiveStreamBuilder.Trade(1),
                LiveStreamBuilder.Mapping(3, 1, DbnSType.RawSymbol, "ESH7", "ESH7"),
                LiveStreamBuilder.Trade(1),
                LiveStreamBuilder.Mapping(3, 1, DbnSType.RawSymbol, "ESM7", "ESM7"),
                LiveStreamBuilder.Trade(1));

            List<IRecord> records = await ReadAllAsync(stream);

            Assert.IsNull(records[0].Symbol);
            Assert.AreEqual("ESH7", records[2].Symbol);
            Assert.AreEqual("ESM7", records[4].Symbol);
        }

        [TestMethod]
        public async Task UnmappedInstrument_SymbolIsNull()
        {
            byte[] stream = LiveStreamBuilder.Build(3, LiveStreamBuilder.Mapping(3, 1, DbnSType.RawSymbol, "ESH7", "ESH7"), LiveStreamBuilder.Trade(2));

            List<IRecord> records = await ReadAllAsync(stream);

            Assert.IsNull(records[1].Symbol);
        }

        [TestMethod]
        public async Task MappingRecord_IsDelivered_WithItsSymbolUnset()
        {
            byte[] stream = LiveStreamBuilder.Build(3, LiveStreamBuilder.Mapping(3, 1, DbnSType.Parent, "ES.FUT", "ESH7"));

            SymbolMappingRecordDbn mapping = (SymbolMappingRecordDbn)(await ReadAllAsync(stream)).Single();

            Assert.AreEqual("ES.FUT", mapping.STypeInSymbol);
            Assert.AreEqual("ESH7", mapping.STypeOutSymbol);
            Assert.IsNull(mapping.Symbol);
        }

        [TestMethod]
        public async Task OneByteReads_DecodeEveryRecord()
        {
            byte[] stream = LiveStreamBuilder.Build(
                3,
                LiveStreamBuilder.Mapping(3, 1, DbnSType.RawSymbol, "ESH7", "ESH7"),
                LiveStreamBuilder.Trade(1),
                LiveStreamBuilder.Raw(RType.InstrumentDef, 520, 1),
                LiveStreamBuilder.System(3, LiveSystemCode.Heartbeat, "Heartbeat"));

            List<IRecord> records = await ReadAllAsync(new TrickleStream(stream));

            Assert.AreEqual(4, records.Count);
            Assert.AreEqual("ESH7", records[1].Symbol);
            Assert.AreEqual("ESH7", records[2].Symbol);
        }

        [TestMethod]
        public async Task ManyRecords_SpanSeveralBuffers_EveryRecordDecoded()
        {
            int count = (3 * DbnDecoder.BufferBytes / 48) + 10;
            byte[][] trades = Enumerable.Range(0, count).Select(index => LiveStreamBuilder.Trade((uint)index)).ToArray();

            List<IRecord> records = await ReadAllAsync(LiveStreamBuilder.Build(3, trades));

            Assert.AreEqual(count, records.Count);
            CollectionAssert.AreEqual(Enumerable.Range(0, count).Select(index => (uint)index).ToArray(), records.Select(record => record.InstrumentId).ToArray());
        }

        [TestMethod]
        public async Task CurrentRecordBytes_AreTheRecordsBytes()
        {
            byte[] mapping = LiveStreamBuilder.Mapping(3, 1, DbnSType.RawSymbol, "ESH7", "ESH7");
            byte[] trade = LiveStreamBuilder.Trade(1);
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(new MemoryStream(LiveStreamBuilder.Build(3, mapping, trade))))
            {
                await decoder.ReadMetadataAsync(CancellationToken.None);

                await decoder.NextRecordAsync(CancellationToken.None);
                CollectionAssert.AreEqual(mapping, decoder.CurrentRecordBytes.ToArray());
                await decoder.NextRecordAsync(CancellationToken.None);
                CollectionAssert.AreEqual(trade, decoder.CurrentRecordBytes.ToArray());
            }
        }

        [TestMethod]
        public async Task UnknownRType_Throws()
        {
            byte[] stream = LiveStreamBuilder.Build(3, LiveStreamBuilder.Raw((RType)0x99, 16, 1));

            InvalidDataException ex = await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadAllAsync(stream));

            StringAssert.Contains(ex.Message, "0x99");
        }

        [TestMethod]
        public async Task RecordShorterThanItsHeader_Throws()
        {
            byte[] record = LiveStreamBuilder.Trade(1);
            record[0] = 2;

            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadAllAsync(LiveStreamBuilder.Build(3, record)));
        }

        [TestMethod]
        public async Task TruncatedRecord_Throws()
        {
            byte[] stream = LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(1), LiveStreamBuilder.Trade(2));

            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadAllAsync(stream.Take(stream.Length - 5).ToArray()));
        }

        [TestMethod]
        public async Task V1Stream_DecodesMappingAndData()
        {
            byte[] mapping = LiveStreamBuilder.Mapping(1, 1, DbnSType.RawSymbol, "ESH7", "ESH7");
            Assert.AreEqual(80, mapping.Length, "the v1 mapping layout");
            byte[] stream = LiveStreamBuilder.Build(1, mapping, LiveStreamBuilder.System(1, LiveSystemCode.Heartbeat, "Heartbeat"), LiveStreamBuilder.Trade(1));

            List<IRecord> records = await ReadAllAsync(stream);

            Assert.AreEqual("ESH7", ((SymbolMappingRecordDbn)records[0]).STypeOutSymbol);
            Assert.IsTrue(((SystemRecordDbn)records[1]).IsHeartbeat);
            Assert.AreEqual("ESH7", records[2].Symbol);
        }

        [TestMethod]
        public async Task Cancelled_WhileWaiting_ThrowsAndDisposesCleanly()
        {
            byte[] metadata = LiveStreamBuilder.Build(3);
            LiveDbnDecoder decoder = new LiveDbnDecoder(new PendingStream(metadata));
            await decoder.ReadMetadataAsync(CancellationToken.None);
            using(CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
            {
                await Assert.ThrowsExceptionAsync<TaskCanceledException>(async () => await decoder.NextRecordAsync(cancellation.Token));
            }

            decoder.Dispose();
            decoder.Dispose();
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(async () => await decoder.NextRecordAsync(CancellationToken.None));
        }

        [TestMethod]
        public async Task DisposedWhileReading_TheReadEndsDisposed_NotWithItsBytesInAFreedBuffer()
        {
            GatedStream stream = new GatedStream(LiveStreamBuilder.Build(3));
            LiveDbnDecoder decoder = new LiveDbnDecoder(stream);
            await decoder.ReadMetadataAsync(CancellationToken.None);
            ValueTask<IRecord> pending = decoder.NextRecordAsync(CancellationToken.None);
            Assert.IsFalse(pending.IsCompleted, "the read waits for the stream");

            decoder.Dispose();
            stream.Release(LiveStreamBuilder.Trade(1));

            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(async () => await pending);
        }

        [TestMethod]
        public async Task AfterMalformedMetadata_RecordsAreRefused()
        {
            byte[] notDbn = new byte[64];
            notDbn[0] = (byte)'X';
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(new MemoryStream(notDbn)))
            {
                await Assert.ThrowsExceptionAsync<InvalidDataException>(() => decoder.ReadMetadataAsync(CancellationToken.None));

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await decoder.NextRecordAsync(CancellationToken.None));
            }
        }

        [TestMethod]
        public async Task AfterARecordFailsToDecode_TheNextReadIsRefused()
        {
            // a CBBO record whose side is 0, which the CBBO reader refuses
            byte[] stream = LiveStreamBuilder.Build(3, LiveStreamBuilder.Raw(RType.Cbbo1S, 80, 1), LiveStreamBuilder.Trade(1));
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(new MemoryStream(stream)))
            {
                await decoder.ReadMetadataAsync(CancellationToken.None);
                await Assert.ThrowsExceptionAsync<InvalidDataException>(async () => await decoder.NextRecordAsync(CancellationToken.None));

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(async () => await decoder.NextRecordAsync(CancellationToken.None));
            }
        }

        private static Task<List<IRecord>> ReadAllAsync(byte[] stream, bool mbp1RecordsAreTbbo = false)
        {
            return ReadAllAsync(new MemoryStream(stream), mbp1RecordsAreTbbo);
        }

        private static async Task<List<IRecord>> ReadAllAsync(Stream stream, bool mbp1RecordsAreTbbo = false)
        {
            List<IRecord> records = new List<IRecord>();
            using(LiveDbnDecoder decoder = new LiveDbnDecoder(stream))
            {
                decoder.Mbp1RecordsAreTbbo = mbp1RecordsAreTbbo;
                await decoder.ReadMetadataAsync(CancellationToken.None);
                IRecord record;
                while((record = await decoder.NextRecordAsync(CancellationToken.None)) != null)
                {
                    records.Add(record);
                }
            }

            return records;
        }

        /// <summary>Serves its bytes one at a time, as a socket may.</summary>
        private sealed class TrickleStream : MemoryStream
        {
            public TrickleStream(byte[] bytes)
                : base(bytes, writable: false)
            {
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                return base.ReadAsync(buffer.Slice(0, Math.Min(1, buffer.Length)), cancellationToken);
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                return base.Read(buffer, offset, Math.Min(1, count));
            }
        }

        /// <summary>Serves its bytes, then holds the next read until the test releases more, as a socket does when data arrives late.</summary>
        private sealed class GatedStream : MemoryStream
        {
            private readonly TaskCompletionSource<byte[]> next = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

            public GatedStream(byte[] bytes)
                : base(bytes, writable: false)
            {
            }

            public void Release(byte[] bytes)
            {
                this.next.SetResult(bytes);
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                int read = await base.ReadAsync(buffer, cancellationToken);
                if(read > 0)
                {
                    return read;
                }

                byte[] late = await this.next.Task;
                late.CopyTo(buffer);
                return late.Length;
            }
        }

        /// <summary>Serves its bytes, then waits for more that never come, as a quiet socket does, until the read is cancelled.</summary>
        private sealed class PendingStream : MemoryStream
        {
            public PendingStream(byte[] bytes)
                : base(bytes, writable: false)
            {
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                int read = await base.ReadAsync(buffer, cancellationToken);
                if(read > 0)
                {
                    return read;
                }

                await Task.Delay(Timeout.Infinite, cancellationToken);
                return 0;
            }
        }
    }
}
