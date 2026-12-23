using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.DataModel.Json;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The record interfaces read the same values from a JSON record and a DBN record that carry the same data, and read an undefined price, quantity or timestamp as null whatever
    /// the concrete record holds for it.
    /// </summary>
    [TestClass]
    public class RecordInterfaceTests
    {
        private static readonly DateTime TsEvent = new DateTime(2026, 10, 16, 14, 30, 0, DateTimeKind.Utc);
        private static readonly DateTime TsReceived = TsEvent.AddTicks(1234);
        private static readonly DateTime TsRef = TsEvent.Date.AddDays(-1);
        private static readonly DateTime Expiration = new DateTime(2026, 12, 18, 14, 30, 0, DateTimeKind.Utc);
        private static readonly DateTime Activation = new DateTime(2025, 12, 19, 23, 0, 0, DateTimeKind.Utc);

        [TestMethod]
        public void Bbo_JsonAndDbn_ReadTheSameValues()
        {
            BboRecordJson jsonRecord = new BboRecordJson
            {
                Header = Header(RType.Bbo1S),
                Price = 21000.25,
                Size = 3,
                Side = TradeAggressor.Buyer,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                Sequence = 77,
                Levels = new[]
                {
                    new Mbp1LevelJson
                    {
                        BidPrice = 21000.0,
                        AskPrice = 21000.5,
                        BidSize = 10,
                        AskSize = 12,
                        BidCount = 4,
                        AskCount = 5,
                    },
                },
                Symbol = "MNQZ6",
            };
            BboRecordDbn dbnRecord = new BboRecordDbn
            {
                RecordType = RType.Bbo1S,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 21000.25,
                Size = 3,
                Side = TradeAggressor.Buyer,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                Sequence = 77,
                Level = new Mbp1LevelDbn
                {
                    BidPrice = 21000.0,
                    AskPrice = 21000.5,
                    BidSize = 10,
                    AskSize = 12,
                    BidCount = 4,
                    AskCount = 5,
                },
                Symbol = "MNQZ6",
            };

            foreach(IBboRecord record in new IBboRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Bbo1S, "MNQZ6");
                Assert.AreEqual(21000.25, record.Price);
                Assert.AreEqual(3u, record.Size);
                Assert.AreEqual(TradeAggressor.Buyer, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(77u, record.Sequence);
                Assert.AreEqual(21000.0, record.BidPrice);
                Assert.AreEqual(21000.5, record.AskPrice);
                Assert.AreEqual(10u, record.BidSize);
                Assert.AreEqual(12u, record.AskSize);
                Assert.AreEqual(4u, record.BidCount);
                Assert.AreEqual(5u, record.AskCount);
            }
        }

        [TestMethod]
        public void Bbo_UndefinedPricesAndNoLevel_ReadAsNull()
        {
            BboRecordJson jsonRecord = new BboRecordJson
            {
                Header = Header(RType.Bbo1S),
                Price = null,
                Levels = new[]
                {
                    new Mbp1LevelJson
                    {
                        BidPrice = double.NaN,
                        AskPrice = double.NaN,
                    },
                },
            };
            BboRecordDbn dbnRecord = new BboRecordDbn
            {
                Price = double.NaN,
                Level = new Mbp1LevelDbn
                {
                    BidPrice = double.NaN,
                    AskPrice = double.NaN,
                },
            };

            foreach(IBboRecord record in new IBboRecord[] { jsonRecord, dbnRecord })
            {
                Assert.IsNull(record.Price);
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
            }

            IBboRecord withoutLevels = new BboRecordJson { Header = Header(RType.Bbo1S) };
            IBboRecord withoutLevel = new BboRecordDbn();
            foreach(IBboRecord record in new[] { withoutLevels, withoutLevel })
            {
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
                Assert.AreEqual(0u, record.BidSize);
                Assert.AreEqual(0u, record.AskCount);
            }
        }

        [TestMethod]
        public void Cbbo_JsonAndDbn_ReadTheSameValues()
        {
            CbboRecordJson jsonRecord = new CbboRecordJson
            {
                Header = Header(RType.Cbbo1S),
                Price = 4.05,
                Size = 2,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                Levels = new[]
                {
                    new CbboLevel1RecordJson
                    {
                        BidPrice = 4.0,
                        AskPrice = 4.1,
                        BidSize = 20,
                        AskSize = 30,
                        BidPublisherId = 21,
                        AskPublisherId = 22,
                    },
                },
                Symbol = "SPXW  261016C06600000",
            };
            CbboRecordDbn dbnRecord = new CbboRecordDbn
            {
                RecordType = RType.Cbbo1S,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 4.05,
                Size = 2,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                BidPrice = 4.0,
                AskPrice = 4.1,
                BidSize = 20,
                AskSize = 30,
                BidPublisherId = 21,
                AskPublisherId = 22,
                Symbol = "SPXW  261016C06600000",
            };

            foreach(ICbboRecord record in new ICbboRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Cbbo1S, "SPXW  261016C06600000");
                Assert.AreEqual(4.05, record.Price);
                Assert.AreEqual(2u, record.Size);
                Assert.AreEqual(TradeAggressor.Seller, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(4.0, record.BidPrice);
                Assert.AreEqual(4.1, record.AskPrice);
                Assert.AreEqual(20u, record.BidSize);
                Assert.AreEqual(30u, record.AskSize);
                Assert.AreEqual((ushort)21, record.BidPublisherId);
                Assert.AreEqual((ushort)22, record.AskPublisherId);
            }
        }

        [TestMethod]
        public void Cbbo_UndefinedPrices_ReadAsNull()
        {
            CbboRecordJson jsonRecord = new CbboRecordJson
            {
                Header = Header(RType.Cbbo1S),
                Price = null,
                Levels = new[]
                {
                    new CbboLevel1RecordJson
                    {
                        BidPrice = double.NaN,
                        AskPrice = double.NaN,
                    },
                },
            };
            CbboRecordDbn dbnRecord = new CbboRecordDbn
            {
                Price = double.NaN,
                BidPrice = double.NaN,
                AskPrice = double.NaN,
            };

            foreach(ICbboRecord record in new ICbboRecord[] { jsonRecord, dbnRecord })
            {
                Assert.IsNull(record.Price);
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
            }
        }

        [TestMethod]
        public void Tcbbo_JsonAndDbn_ReadTheSameValues()
        {
            TcbboRecordJson jsonRecord = new TcbboRecordJson
            {
                Header = Header(RType.Tcbbo),
                Price = 4.05,
                Size = 2,
                Action = OrderBookAction.Trade,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                TsInDelta = 5150,
                Levels = new[]
                {
                    new CbboLevel1RecordJson
                    {
                        BidPrice = 4.0,
                        AskPrice = 4.1,
                        BidSize = 20,
                        AskSize = 30,
                        BidPublisherId = 21,
                        AskPublisherId = 22,
                    },
                },
                Symbol = "SPXW  261016C06600000",
            };
            TcbboRecordDbn dbnRecord = new TcbboRecordDbn
            {
                RecordType = RType.Tcbbo,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 4.05,
                Size = 2,
                Action = OrderBookAction.Trade,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                TsInDelta = 5150,
                Level = new CbboLevelDbn
                {
                    BidPrice = 4.0,
                    AskPrice = 4.1,
                    BidSize = 20,
                    AskSize = 30,
                    BidPublisherId = 21,
                    AskPublisherId = 22,
                },
                Symbol = "SPXW  261016C06600000",
            };

            foreach(ITcbboRecord record in new ITcbboRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Tcbbo, "SPXW  261016C06600000");
                Assert.AreEqual(4.05, record.Price);
                Assert.AreEqual(2u, record.Size);
                Assert.AreEqual(OrderBookAction.Trade, record.Action);
                Assert.AreEqual(TradeAggressor.Seller, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(5150, record.TsInDelta);
                Assert.AreEqual(4.0, record.BidPrice);
                Assert.AreEqual(4.1, record.AskPrice);
                Assert.AreEqual(20u, record.BidSize);
                Assert.AreEqual(30u, record.AskSize);
                Assert.AreEqual((ushort)21, record.BidPublisherId);
                Assert.AreEqual((ushort)22, record.AskPublisherId);
            }
        }

        [TestMethod]
        public void Tcbbo_UndefinedLevelPrices_ReadAsNull()
        {
            TcbboRecordJson jsonRecord = new TcbboRecordJson
            {
                Header = Header(RType.Tcbbo),
                Levels = new[]
                {
                    new CbboLevel1RecordJson
                    {
                        BidPrice = double.NaN,
                        AskPrice = double.NaN,
                    },
                },
            };
            TcbboRecordDbn dbnRecord = new TcbboRecordDbn
            {
                Level = new CbboLevelDbn
                {
                    BidPrice = double.NaN,
                    AskPrice = double.NaN,
                },
            };

            foreach(ITcbboRecord record in new ITcbboRecord[] { jsonRecord, dbnRecord })
            {
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
            }
        }

        [TestMethod]
        public void Trade_JsonAndDbn_ReadTheSameValues()
        {
            TradeRecordJson jsonRecord = new TradeRecordJson
            {
                Header = Header(RType.Mbp0),
                Price = 6600.25,
                Size = 0,
                Action = OrderBookAction.Trade,
                Side = TradeAggressor.None,
                Flags = MessageInfoBits.Last,
                Depth = 0,
                TsReceivedUtc = TsReceived,
                TsInDelta = 950,
                Sequence = 123456,
                Symbol = "SPX",
            };
            TradeRecordDbn dbnRecord = new TradeRecordDbn
            {
                RecordType = RType.Mbp0,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 6600.25,
                Size = 0,
                Action = OrderBookAction.Trade,
                Side = TradeAggressor.None,
                Flags = MessageInfoBits.Last,
                Depth = 0,
                TsReceivedUtc = TsReceived,
                TsInDelta = 950,
                Sequence = 123456,
                Symbol = "SPX",
            };

            foreach(ITradeRecord record in new ITradeRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Mbp0, "SPX");
                Assert.AreEqual(6600.25, record.Price);
                Assert.AreEqual(0u, record.Size);
                Assert.AreEqual(OrderBookAction.Trade, record.Action);
                Assert.AreEqual(TradeAggressor.None, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual((byte)0, record.Depth);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(950, record.TsInDelta);
                Assert.AreEqual(123456u, record.Sequence);
            }
        }

        [TestMethod]
        public void Trade_DepthAboveAByte_IsRefused()
        {
            // DBN carries depth in one byte, so a JSON depth past it cannot come from Databento
            ITradeRecord record = new TradeRecordJson
            {
                Header = Header(RType.Mbp0),
                Depth = 256,
            };

            Assert.ThrowsException<OverflowException>(() => record.Depth);
        }

        [TestMethod]
        public void Ohlcv_JsonAndDbn_ReadTheSameValues()
        {
            OhlcvRecordJson jsonRecord = new OhlcvRecordJson
            {
                Header = Header(RType.Ohlcv1M),
                Open = 600.1,
                High = 601.2,
                Low = 599.3,
                Close = 600.4,
                Volume = 125000,
                Symbol = "QQQ",
            };
            OhlcvRecordDbn dbnRecord = new OhlcvRecordDbn
            {
                RecordType = RType.Ohlcv1M,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Open = 600.1,
                High = 601.2,
                Low = 599.3,
                Close = 600.4,
                Volume = 125000,
                Symbol = "QQQ",
            };

            foreach(IOhlcvRecord record in new IOhlcvRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Ohlcv1M, "QQQ");
                Assert.AreEqual(600.1, record.Open);
                Assert.AreEqual(601.2, record.High);
                Assert.AreEqual(599.3, record.Low);
                Assert.AreEqual(600.4, record.Close);
                Assert.AreEqual(125000ul, record.Volume);
            }
        }

        [TestMethod]
        public void Ohlcv_NegativeJsonVolume_IsRefused()
        {
            IOhlcvRecord record = new OhlcvRecordJson
            {
                Header = Header(RType.Ohlcv1M),
                Volume = -1,
            };

            Assert.ThrowsException<OverflowException>(() => record.Volume);
        }

        [TestMethod]
        public void Statistics_JsonAndDbn_ReadTheSameValues()
        {
            StatisticsRecordJson jsonRecord = new StatisticsRecordJson
            {
                Header = Header(RType.Statistics),
                TsReceivedUtc = TsReceived,
                TsRefUtc = TsRef,
                Price = 12.5,
                Quantity = 4200,
                Sequence = 9,
                TsInDelta = 310,
                StatType = 9,
                ChannelId = 3,
                UpdateAction = 1,
                StatFlags = MessageInfoBits.Last,
                Symbol = "SPXW  261016C06600000",
            };
            StatisticsRecordDbn dbnRecord = new StatisticsRecordDbn
            {
                RecordType = RType.Statistics,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                TsReceivedUtc = TsReceived,
                TsRefUtc = TsRef,
                Price = 12.5,
                Quantity = 4200,
                Sequence = 9,
                TsInDelta = 310,
                StatType = 9,
                ChannelId = 3,
                UpdateAction = 1,
                StatFlags = MessageInfoBits.Last,
                Symbol = "SPXW  261016C06600000",
            };

            foreach(IStatisticsRecord record in new IStatisticsRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Statistics, "SPXW  261016C06600000");
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(TsRef, record.TsRefUtc);
                Assert.AreEqual(12.5, record.Price);
                Assert.AreEqual(4200L, record.Quantity);
                Assert.AreEqual(9u, record.Sequence);
                Assert.AreEqual(310, record.TsInDelta);
                Assert.AreEqual((ushort)9, record.StatType);
                Assert.AreEqual((ushort)3, record.ChannelId);
                Assert.AreEqual((byte)1, record.UpdateAction);
                Assert.AreEqual(MessageInfoBits.Last, record.StatFlags);
            }
        }

        [TestMethod]
        [DataRow(long.MaxValue)]
        [DataRow((long)int.MaxValue)]
        public void Statistics_UndefinedPriceAndQuantity_ReadAsNull(long undefinedQuantity)
        {
            // open interest carries no price, and a price statistic no quantity; DBN v1 sends a 32-bit undefined quantity
            StatisticsRecordJson jsonRecord = new StatisticsRecordJson
            {
                Header = Header(RType.Statistics),
                Price = double.NaN,
                Quantity = undefinedQuantity,
            };
            StatisticsRecordDbn dbnRecord = new StatisticsRecordDbn
            {
                Price = double.NaN,
                Quantity = undefinedQuantity,
            };

            foreach(IStatisticsRecord record in new IStatisticsRecord[] { jsonRecord, dbnRecord })
            {
                Assert.IsNull(record.Price);
                Assert.IsNull(record.Quantity);
            }
        }

        [TestMethod]
        public void Mbo_JsonAndDbn_ReadTheSameValues()
        {
            MboRecordJson jsonRecord = new MboRecordJson
            {
                Header = Header(RType.Mbo),
                OrderId = 9_000_000_123UL,
                Price = 501.25,
                Size = 300,
                Flags = MessageInfoBits.Last,
                ChannelId = 7,
                Action = OrderBookAction.Add,
                Side = TradeAggressor.Buyer,
                TsReceivedUtc = TsReceived,
                TsInDelta = 1500,
                Sequence = 88,
                Symbol = "SPY",
            };
            MboRecordDbn dbnRecord = new MboRecordDbn
            {
                RecordType = RType.Mbo,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                OrderId = 9_000_000_123UL,
                Price = 501.25,
                Size = 300,
                Flags = MessageInfoBits.Last,
                ChannelId = 7,
                Action = OrderBookAction.Add,
                Side = TradeAggressor.Buyer,
                TsReceivedUtc = TsReceived,
                TsInDelta = 1500,
                Sequence = 88,
                Symbol = "SPY",
            };

            foreach(IMboRecord record in new IMboRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Mbo, "SPY");
                Assert.AreEqual(9_000_000_123UL, record.OrderId);
                Assert.AreEqual(501.25, record.Price);
                Assert.AreEqual(300u, record.Size);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual((ushort)7, record.ChannelId);
                Assert.AreEqual(OrderBookAction.Add, record.Action);
                Assert.AreEqual(TradeAggressor.Buyer, record.Side);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(1500, record.TsInDelta);
                Assert.AreEqual(88u, record.Sequence);
            }
        }

        [TestMethod]
        public void Mbo_UndefinedPrice_ReadsAsNull()
        {
            // a book clear carries no price
            IMboRecord[] records = { new MboRecordJson { Header = Header(RType.Mbo), Price = double.NaN }, new MboRecordDbn { Price = double.NaN } };

            foreach(IMboRecord record in records)
            {
                Assert.IsNull(record.Price);
            }
        }

        [TestMethod]
        public void Mbo_JsonDeltaAboveAnInt_IsRefused()
        {
            IMboRecord record = new MboRecordJson { Header = Header(RType.Mbo), TsInDelta = (long)int.MaxValue + 1 };

            Assert.ThrowsException<OverflowException>(() => record.TsInDelta);
        }

        [TestMethod]
        public void Mbp1_JsonAndDbn_ReadTheSameValues()
        {
            Mbp1RecordJson jsonRecord = new Mbp1RecordJson
            {
                Header = Header(RType.Mbp1),
                Price = 501.25,
                Size = 100,
                Action = OrderBookAction.Modify,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                Depth = 2,
                TsReceivedUtc = TsReceived,
                TsInDelta = 900,
                Sequence = 61,
                Levels = new[] { JsonLevel(501.0, 501.5) },
                Symbol = "SPY",
            };
            Mbp1RecordDbn dbnRecord = new Mbp1RecordDbn
            {
                RecordType = RType.Mbp1,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 501.25,
                Size = 100,
                Action = OrderBookAction.Modify,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                Depth = 2,
                TsReceivedUtc = TsReceived,
                TsInDelta = 900,
                Sequence = 61,
                BidPrice = 501.0,
                AskPrice = 501.5,
                BidSize = 10,
                AskSize = 12,
                BidCount = 4,
                AskCount = 5,
                Symbol = "SPY",
            };

            foreach(IMbp1Record record in new IMbp1Record[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Mbp1, "SPY");
                Assert.AreEqual(501.25, record.Price);
                Assert.AreEqual(100u, record.Size);
                Assert.AreEqual(OrderBookAction.Modify, record.Action);
                Assert.AreEqual(TradeAggressor.Seller, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual((byte)2, record.Depth);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(900, record.TsInDelta);
                Assert.AreEqual(61u, record.Sequence);
                Assert.AreEqual(501.0, record.BidPrice);
                Assert.AreEqual(501.5, record.AskPrice);
                Assert.AreEqual(10u, record.BidSize);
                Assert.AreEqual(12u, record.AskSize);
                Assert.AreEqual(4u, record.BidCount);
                Assert.AreEqual(5u, record.AskCount);
            }
        }

        [TestMethod]
        public void Mbp1_UndefinedPricesAndNoLevels_ReadAsNull()
        {
            IMbp1Record[] undefined =
            {
                new Mbp1RecordJson { Header = Header(RType.Mbp1), Price = double.NaN, Levels = new[] { JsonLevel(double.NaN, double.NaN) } },
                new Mbp1RecordDbn { Price = double.NaN, BidPrice = double.NaN, AskPrice = double.NaN },
            };
            foreach(IMbp1Record record in undefined)
            {
                Assert.IsNull(record.Price);
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
            }

            IMbp1Record withoutLevels = new Mbp1RecordJson { Header = Header(RType.Mbp1) };
            Assert.IsNull(withoutLevels.BidPrice);
            Assert.IsNull(withoutLevels.AskPrice);
            Assert.AreEqual(0u, withoutLevels.BidSize);
            Assert.AreEqual(0u, withoutLevels.AskCount);
        }

        [TestMethod]
        public void Mbp1_JsonDepthAboveAByteOrDeltaAboveAnInt_IsRefused()
        {
            // DBN carries depth in one byte and the delta in four, so a JSON value past them cannot come from Databento
            IMbp1Record deep = new Mbp1RecordJson { Header = Header(RType.Mbp1), Depth = 256 };
            IMbp1Record late = new Mbp1RecordJson { Header = Header(RType.Mbp1), TsInDelta = (long)int.MaxValue + 1 };

            Assert.ThrowsException<OverflowException>(() => deep.Depth);
            Assert.ThrowsException<OverflowException>(() => late.TsInDelta);
        }

        [TestMethod]
        public void Mbp10_JsonAndDbn_ReadTheSameValues()
        {
            Mbp10RecordJson jsonRecord = new Mbp10RecordJson
            {
                Header = Header(RType.Mbp10),
                Price = 500.0,
                Size = 5,
                Action = OrderBookAction.Cancel,
                Side = TradeAggressor.Buyer,
                Flags = MessageInfoBits.Last,
                Depth = 3,
                TsReceivedUtc = TsReceived,
                TsInDelta = 700,
                Sequence = 12,
                Levels = Enumerable.Range(0, 10).Select(i => JsonLevel(500.0 - i, 501.0 + i)).ToArray(),
                Symbol = "SPY",
            };
            Mbp10RecordDbn dbnRecord = new Mbp10RecordDbn
            {
                RecordType = RType.Mbp10,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 500.0,
                Size = 5,
                Action = OrderBookAction.Cancel,
                Side = TradeAggressor.Buyer,
                Flags = MessageInfoBits.Last,
                Depth = 3,
                TsReceivedUtc = TsReceived,
                TsInDelta = 700,
                Sequence = 12,
                Levels = Enumerable.Range(0, 10).Select(i => DbnLevel(500.0 - i, 501.0 + i)).ToArray(),
                Symbol = "SPY",
            };

            foreach(IMbp10Record record in new IMbp10Record[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Mbp10, "SPY");
                Assert.AreEqual(500.0, record.Price);
                Assert.AreEqual(5u, record.Size);
                Assert.AreEqual(OrderBookAction.Cancel, record.Action);
                Assert.AreEqual(TradeAggressor.Buyer, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual((byte)3, record.Depth);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(700, record.TsInDelta);
                Assert.AreEqual(12u, record.Sequence);
                Assert.AreEqual(10, record.Levels.Count);
                for(int i = 0; i < 10; ++i)
                {
                    Assert.AreEqual(500.0 - i, record.Levels[i].BidPrice);
                    Assert.AreEqual(501.0 + i, record.Levels[i].AskPrice);
                    Assert.AreEqual(10u, record.Levels[i].BidSize);
                    Assert.AreEqual(12u, record.Levels[i].AskSize);
                    Assert.AreEqual(4u, record.Levels[i].BidCount);
                    Assert.AreEqual(5u, record.Levels[i].AskCount);
                }
            }
        }

        [TestMethod]
        public void Mbp10_UndefinedPricesAndNoLevels_ReadAsNullAndEmpty()
        {
            IMbp10Record[] undefined =
            {
                new Mbp10RecordJson { Header = Header(RType.Mbp10), Price = double.NaN, Levels = new[] { JsonLevel(double.NaN, double.NaN) } },
                new Mbp10RecordDbn { Price = double.NaN, Levels = new[] { DbnLevel(double.NaN, double.NaN) } },
            };
            foreach(IMbp10Record record in undefined)
            {
                Assert.IsNull(record.Price);
                Assert.IsNull(record.Levels[0].BidPrice);
                Assert.IsNull(record.Levels[0].AskPrice);
            }

            foreach(IMbp10Record record in new IMbp10Record[] { new Mbp10RecordJson(), new Mbp10RecordDbn() })
            {
                Assert.IsNotNull(record.Levels);
                Assert.AreEqual(0, record.Levels.Count);
            }
        }

        [TestMethod]
        public void Mbp10_JsonDepthAboveAByte_IsRefused()
        {
            IMbp10Record record = new Mbp10RecordJson { Header = Header(RType.Mbp10), Depth = 256 };

            Assert.ThrowsException<OverflowException>(() => record.Depth);
        }

        [TestMethod]
        public void Tbbo_JsonAndDbn_ReadTheSameValues()
        {
            TbboRecordJson jsonRecord = new TbboRecordJson
            {
                Header = Header(RType.Mbp1),
                Price = 501.25,
                Size = 200,
                Action = OrderBookAction.Trade,
                Side = TradeAggressor.Buyer,
                Flags = MessageInfoBits.Last,
                Depth = 1,
                TsReceivedUtc = TsReceived,
                TsInDelta = 800,
                Sequence = 33,
                Levels = new[] { JsonLevel(501.0, 501.5) },
                Symbol = "SPY",
            };
            TbboRecordDbn dbnRecord = new TbboRecordDbn
            {
                RecordType = RType.Mbp1,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 501.25,
                Size = 200,
                Action = OrderBookAction.Trade,
                Side = TradeAggressor.Buyer,
                Flags = MessageInfoBits.Last,
                Depth = 1,
                TsReceivedUtc = TsReceived,
                TsInDelta = 800,
                Sequence = 33,
                Level = DbnLevel(501.0, 501.5),
                Symbol = "SPY",
            };

            foreach(ITbboRecord record in new ITbboRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Mbp1, "SPY");
                Assert.AreEqual(501.25, record.Price);
                Assert.AreEqual(200u, record.Size);
                Assert.AreEqual(OrderBookAction.Trade, record.Action);
                Assert.AreEqual(TradeAggressor.Buyer, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual((byte)1, record.Depth);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(800, record.TsInDelta);
                Assert.AreEqual(33u, record.Sequence);
                Assert.AreEqual(501.0, record.BidPrice);
                Assert.AreEqual(501.5, record.AskPrice);
                Assert.AreEqual(10u, record.BidSize);
                Assert.AreEqual(12u, record.AskSize);
                Assert.AreEqual(4u, record.BidCount);
                Assert.AreEqual(5u, record.AskCount);
            }
        }

        [TestMethod]
        public void Tbbo_UndefinedPricesAndNoLevel_ReadAsNull()
        {
            ITbboRecord[] undefined =
            {
                new TbboRecordJson { Header = Header(RType.Mbp1), Price = double.NaN, Levels = new[] { JsonLevel(double.NaN, double.NaN) } },
                new TbboRecordDbn { Price = double.NaN, Level = DbnLevel(double.NaN, double.NaN) },
            };
            foreach(ITbboRecord record in undefined)
            {
                Assert.IsNull(record.Price);
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
            }

            foreach(ITbboRecord record in new ITbboRecord[] { new TbboRecordJson { Header = Header(RType.Mbp1) }, new TbboRecordDbn() })
            {
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
                Assert.AreEqual(0u, record.BidSize);
                Assert.AreEqual(0u, record.AskCount);
            }
        }

        [TestMethod]
        public void Tbbo_JsonDepthAboveAByteOrDeltaAboveAnInt_IsRefused()
        {
            ITbboRecord deep = new TbboRecordJson { Header = Header(RType.Mbp1), Depth = 256 };
            ITbboRecord late = new TbboRecordJson { Header = Header(RType.Mbp1), TsInDelta = (long)int.MaxValue + 1 };

            Assert.ThrowsException<OverflowException>(() => deep.Depth);
            Assert.ThrowsException<OverflowException>(() => late.TsInDelta);
        }

        [TestMethod]
        public void Cmbp1_JsonAndDbn_ReadTheSameValues()
        {
            Cmbp1RecordJson jsonRecord = new Cmbp1RecordJson
            {
                Header = Header(RType.Cmbp1),
                Price = 4.05,
                Size = 2,
                Action = OrderBookAction.Add,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                TsInDelta = 600,
                Levels = new[]
                {
                    new CbboLevel1RecordJson
                    {
                        BidPrice = 4.0,
                        AskPrice = 4.1,
                        BidSize = 7,
                        AskSize = 9,
                        BidPublisherId = 20,
                        AskPublisherId = 21,
                    },
                },
                Symbol = "SPXW  261016C06600000",
            };
            Cmbp1RecordDbn dbnRecord = new Cmbp1RecordDbn
            {
                RecordType = RType.Cmbp1,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                Price = 4.05,
                Size = 2,
                Action = OrderBookAction.Add,
                Side = TradeAggressor.Seller,
                Flags = MessageInfoBits.Last,
                TsReceivedUtc = TsReceived,
                TsInDelta = 600,
                Level = new CbboLevelDbn
                {
                    BidPrice = 4.0,
                    AskPrice = 4.1,
                    BidSize = 7,
                    AskSize = 9,
                    BidPublisherId = 20,
                    AskPublisherId = 21,
                },
                Symbol = "SPXW  261016C06600000",
            };

            foreach(ICmbp1Record record in new ICmbp1Record[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Cmbp1, "SPXW  261016C06600000");
                Assert.AreEqual(4.05, record.Price);
                Assert.AreEqual(2u, record.Size);
                Assert.AreEqual(OrderBookAction.Add, record.Action);
                Assert.AreEqual(TradeAggressor.Seller, record.Side);
                Assert.AreEqual(MessageInfoBits.Last, record.Flags);
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(600, record.TsInDelta);
                Assert.AreEqual(4.0, record.BidPrice);
                Assert.AreEqual(4.1, record.AskPrice);
                Assert.AreEqual(7u, record.BidSize);
                Assert.AreEqual(9u, record.AskSize);
                Assert.AreEqual((ushort)20, record.BidPublisherId);
                Assert.AreEqual((ushort)21, record.AskPublisherId);
            }
        }

        [TestMethod]
        public void Cmbp1_UndefinedPricesAndNoLevel_ReadAsNull()
        {
            ICmbp1Record[] undefined =
            {
                new Cmbp1RecordJson
                {
                    Header = Header(RType.Cmbp1),
                    Price = double.NaN,
                    Levels = new[] { new CbboLevel1RecordJson { BidPrice = double.NaN, AskPrice = double.NaN } },
                },
                new Cmbp1RecordDbn { Price = double.NaN, Level = new CbboLevelDbn { BidPrice = double.NaN, AskPrice = double.NaN } },
            };
            foreach(ICmbp1Record record in undefined)
            {
                Assert.IsNull(record.Price);
                Assert.IsNull(record.BidPrice);
                Assert.IsNull(record.AskPrice);
            }

            foreach(ICmbp1Record record in new ICmbp1Record[] { new Cmbp1RecordJson { Header = Header(RType.Cmbp1) }, new Cmbp1RecordDbn() })
            {
                Assert.IsNull(record.BidPrice);
                Assert.AreEqual(0u, record.AskSize);
                Assert.AreEqual((ushort)0, record.BidPublisherId);
            }
        }

        [TestMethod]
        public void Cmbp1_NegativeJsonLevelSize_IsRefused()
        {
            ICmbp1Record record = new Cmbp1RecordJson
            {
                Header = Header(RType.Cmbp1),
                Levels = new[] { new CbboLevel1RecordJson { BidSize = -1 } },
            };

            Assert.ThrowsException<OverflowException>(() => record.BidSize);
        }

        [TestMethod]
        public void Imbalance_JsonAndDbn_ReadTheSameValues()
        {
            DateTime auction = new DateTime(2026, 10, 16, 16, 0, 0, DateTimeKind.Utc);
            ImbalanceRecordJson jsonRecord = new ImbalanceRecordJson
            {
                Header = Header(RType.Imbalance),
                TsReceivedUtc = TsReceived,
                RefPrice = 501.25,
                AuctionTime = auction,
                ContinuousBookClearingPrice = 501.3,
                AuctionInterestClearingPrice = 501.35,
                SsrFillingPrice = 501.4,
                IndicativeMatchPrice = 501.45,
                UpperCollar = 526.0,
                LowerCollar = 476.0,
                PairedQty = 1000,
                TotalImbalanceQty = 2000,
                MarketImbalanceQty = 300,
                UnpairedQty = 400,
                AuctionType = "C",
                Side = "B",
                AuctionStatus = 1,
                FreezeStatus = 2,
                NumExtensions = 3,
                UnpairedSide = "S",
                SignificantImbalance = "L",
                Symbol = "SPY",
            };
            ImbalanceRecordDbn dbnRecord = new ImbalanceRecordDbn
            {
                RecordType = RType.Imbalance,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                TsReceivedUtc = TsReceived,
                RefPrice = 501.25,
                AuctionTime = auction,
                ContinuousBookClearingPrice = 501.3,
                AuctionInterestClearingPrice = 501.35,
                SsrFillingPrice = 501.4,
                IndicativeMatchPrice = 501.45,
                UpperCollar = 526.0,
                LowerCollar = 476.0,
                PairedQty = 1000,
                TotalImbalanceQty = 2000,
                MarketImbalanceQty = 300,
                UnpairedQty = 400,
                AuctionType = 'C',
                Side = 'B',
                AuctionStatus = 1,
                FreezeStatus = 2,
                NumExtensions = 3,
                UnpairedSide = 'S',
                SignificantImbalance = 'L',
                Symbol = "SPY",
            };

            foreach(IImbalanceRecord record in new IImbalanceRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Imbalance, "SPY");
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(501.25, record.RefPrice);
                Assert.AreEqual(auction, record.AuctionTime);
                Assert.AreEqual(501.3, record.ContinuousBookClearingPrice);
                Assert.AreEqual(501.35, record.AuctionInterestClearingPrice);
                Assert.AreEqual(501.4, record.SsrFillingPrice);
                Assert.AreEqual(501.45, record.IndicativeMatchPrice);
                Assert.AreEqual(526.0, record.UpperCollar);
                Assert.AreEqual(476.0, record.LowerCollar);
                Assert.AreEqual(1000u, record.PairedQty);
                Assert.AreEqual(2000u, record.TotalImbalanceQty);
                Assert.AreEqual(300u, record.MarketImbalanceQty);
                Assert.AreEqual(400u, record.UnpairedQty);
                Assert.AreEqual('C', record.AuctionType);
                Assert.AreEqual('B', record.Side);
                Assert.AreEqual((byte)1, record.AuctionStatus);
                Assert.AreEqual((byte)2, record.FreezeStatus);
                Assert.AreEqual((byte)3, record.NumExtensions);
                Assert.AreEqual('S', record.UnpairedSide);
                Assert.AreEqual('L', record.SignificantImbalance);
            }
        }

        [TestMethod]
        public void Imbalance_UndefinedValues_ReadAsNullAndNoCharacter()
        {
            IImbalanceRecord[] records =
            {
                new ImbalanceRecordJson
                {
                    Header = Header(RType.Imbalance),
                    RefPrice = double.NaN,
                    ContinuousBookClearingPrice = double.NaN,
                    AuctionInterestClearingPrice = double.NaN,
                    SsrFillingPrice = double.NaN,
                    IndicativeMatchPrice = double.NaN,
                    UpperCollar = double.NaN,
                    LowerCollar = double.NaN,
                    AuctionType = string.Empty,
                },
                new ImbalanceRecordDbn
                {
                    RefPrice = double.NaN,
                    ContinuousBookClearingPrice = double.NaN,
                    AuctionInterestClearingPrice = double.NaN,
                    SsrFillingPrice = double.NaN,
                    IndicativeMatchPrice = double.NaN,
                    UpperCollar = double.NaN,
                    LowerCollar = double.NaN,
                },
            };

            foreach(IImbalanceRecord record in records)
            {
                Assert.IsNull(record.TsReceivedUtc);
                Assert.IsNull(record.RefPrice);
                Assert.IsNull(record.AuctionTime);
                Assert.IsNull(record.ContinuousBookClearingPrice);
                Assert.IsNull(record.AuctionInterestClearingPrice);
                Assert.IsNull(record.SsrFillingPrice);
                Assert.IsNull(record.IndicativeMatchPrice);
                Assert.IsNull(record.UpperCollar);
                Assert.IsNull(record.LowerCollar);
                Assert.AreEqual('\0', record.AuctionType);
                Assert.AreEqual('\0', record.Side);
                Assert.AreEqual('\0', record.UnpairedSide);
                Assert.AreEqual('\0', record.SignificantImbalance);
            }
        }

        [TestMethod]
        public void Status_JsonAndDbn_ReadTheSameValues()
        {
            StatusRecordJson jsonRecord = new StatusRecordJson
            {
                Header = Header(RType.Status),
                TsReceivedUtc = TsReceived,
                Action = 8,
                Reason = 2,
                TradingEvent = 3,
                IsTrading = "Y",
                IsQuoting = "N",
                IsShortSellRestricted = "~",
                Symbol = "SPY",
            };
            StatusRecordDbn dbnRecord = new StatusRecordDbn
            {
                RecordType = RType.Status,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                TsReceivedUtc = TsReceived,
                Action = 8,
                Reason = 2,
                TradingEvent = 3,
                IsTrading = true,
                IsQuoting = false,
                IsShortSellRestricted = null,
                Symbol = "SPY",
            };

            foreach(IStatusRecord record in new IStatusRecord[] { jsonRecord, dbnRecord })
            {
                AssertHeader(record, RType.Status, "SPY");
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual((ushort)8, record.Action);
                Assert.AreEqual((ushort)2, record.Reason);
                Assert.AreEqual((ushort)3, record.TradingEvent);
                Assert.IsTrue(record.IsTrading);
                Assert.IsFalse(record.IsQuoting);
                Assert.IsNull(record.IsShortSellRestricted, "not available reads as null");
            }
        }

        [TestMethod]
        [DataRow("Y", true)]
        [DataRow("N", false)]
        [DataRow("~", null)]
        [DataRow(null, null)]
        public void Status_JsonFlag_ReadsYesNoOrNotAvailable(string flag, bool? expected)
        {
            IStatusRecord record = new StatusRecordJson { IsTrading = flag, IsQuoting = flag, IsShortSellRestricted = flag };

            Assert.AreEqual(expected, record.IsTrading);
            Assert.AreEqual(expected, record.IsQuoting);
            Assert.AreEqual(expected, record.IsShortSellRestricted);
        }

        [TestMethod]
        public void Definition_JsonAndDbn_ReadTheSameValues()
        {
            foreach(IDefinitionRecord record in new IDefinitionRecord[] { DefinitionJson(), DefinitionDbn() })
            {
                AssertHeader(record, RType.InstrumentDef, "ESZ6 C6600 requested");
                Assert.AreEqual(TsReceived, record.TsReceivedUtc);
                Assert.AreEqual(0.25, record.MinPriceIncrement);
                Assert.AreEqual(0.01, record.DisplayFactor);
                Assert.AreEqual(Expiration, record.Expiration);
                Assert.AreEqual(Activation, record.Activation);
                Assert.AreEqual(7000.5, record.HighLimitPrice);
                Assert.AreEqual(6000.5, record.LowLimitPrice);
                Assert.AreEqual(300.0, record.MaxPriceVariation);
                Assert.AreEqual(5.0, record.UnitOfMeasureQty);
                Assert.AreEqual(6600.0, record.StrikePrice);
                Assert.AreEqual("ESZ6 C6600", record.RawSymbol);
                Assert.AreEqual("XCME", record.Exchange);
                Assert.AreEqual("ES", record.Asset);
                Assert.AreEqual("OCAFPS", record.Cfi);
                Assert.AreEqual("OOF", record.SecurityType);
                Assert.AreEqual('C', record.InstrumentClass);
                Assert.AreEqual('A', record.Action);
                Assert.AreEqual(6550.25, record.TradingReferencePrice);
                Assert.AreEqual(12.5, record.MinPriceIncrementAmount);
                Assert.AreEqual(1.5, record.PriceRatio);
                Assert.AreEqual(11, record.InstrumentAttributeValue);
                Assert.AreEqual(12u, record.UnderlyingId);
                Assert.AreEqual(13UL, record.RawInstrumentId);
                Assert.AreEqual(14, record.MarketDepthImplied);
                Assert.AreEqual(15, record.MarketDepth);
                Assert.AreEqual(16u, record.MarketSegmentId);
                Assert.AreEqual(17u, record.MaxTradeVolume);
                Assert.AreEqual(18, record.MinLotSize);
                Assert.AreEqual(19, record.MinLotSizeBlock);
                Assert.AreEqual(20, record.MinLotSizeRoundLot);
                Assert.AreEqual(21u, record.MinTradeVolume);
                Assert.AreEqual(50.0, record.ContractMultiplier);
                Assert.AreEqual(22, record.DecayQuantity);
                Assert.AreEqual(23, record.OriginalContractSize);
                Assert.AreEqual((ushort)24, record.TradingReferenceDate);
                Assert.AreEqual((short)25, record.ApplId);
                Assert.AreEqual((ushort)2026, record.MaturityYear);
                Assert.AreEqual((ushort)26, record.DecayStartDate);
                Assert.AreEqual((ushort)27, record.ChannelId);
                Assert.AreEqual("USD", record.Currency);
                Assert.AreEqual("EUR", record.SettlementCurrency);
                Assert.AreEqual("VT", record.SecuritySubType);
                Assert.AreEqual("EZ", record.Group);
                Assert.AreEqual("IPNT", record.UnitOfMeasure);
                Assert.AreEqual("ESZ6", record.Underlying);
                Assert.AreEqual("CAD", record.StrikePriceCurrency);
                Assert.AreEqual('F', record.MatchAlgorithm);
                Assert.AreEqual((byte)28, record.MdSecurityTradingStatus);
                Assert.AreEqual((byte)29, record.MainFraction);
                Assert.AreEqual((byte)30, record.PriceDisplayFormat);
                Assert.AreEqual((byte)31, record.SettlementPriceType);
                Assert.AreEqual((byte)32, record.SubFraction);
                Assert.AreEqual((byte)33, record.UnderlyingProduct);
                Assert.AreEqual((byte)12, record.MaturityMonth);
                Assert.AreEqual((byte)18, record.MaturityDay);
                Assert.AreEqual((byte)3, record.MaturityWeek);
                Assert.AreEqual('N', record.UserDefinedInstrument);
                Assert.AreEqual((sbyte)1, record.ContractMultiplierUnit);
                Assert.AreEqual((sbyte)-1, record.FlowScheduleType);
                Assert.AreEqual((byte)34, record.TickRule);
                Assert.AreEqual((ushort)2, record.LegCount);
                Assert.AreEqual((ushort)1, record.LegIndex);
                Assert.AreEqual(35u, record.LegInstrumentId);
                Assert.AreEqual("ESZ6 P6600", record.LegRawSymbol);
                Assert.AreEqual('P', record.LegInstrumentClass);
                Assert.AreEqual('B', record.LegSide);
                Assert.AreEqual(12.75, record.LegPrice);
                Assert.AreEqual(-0.45, record.LegDelta);
                Assert.AreEqual(36, record.LegRatioPriceNumerator);
                Assert.AreEqual(37, record.LegRatioPriceDenominator);
                Assert.AreEqual(38, record.LegRatioQtyNumerator);
                Assert.AreEqual(39, record.LegRatioQtyDenominator);
                Assert.AreEqual(40u, record.LegUnderlyingId);
            }
        }

        [TestMethod]
        public void Definition_UndefinedPricesAndTimesAndEmptyTextsAndCodes_ReadAsNull()
        {
            DefinitionRecordJson jsonRecord = new DefinitionRecordJson
            {
                Header = Header(RType.InstrumentDef),
                RawSymbol = string.Empty,
                SettlementCurrency = string.Empty,
                InstrumentClass = string.Empty,
                LegSide = string.Empty,
            };
            DefinitionRecordDbn dbnRecord = new DefinitionRecordDbn
            {
                RawSymbol = string.Empty,
                SettlementCurrency = string.Empty,
            };
            foreach(object record in new object[] { jsonRecord, dbnRecord })
            {
                foreach(PropertyInfo price in record.GetType().GetProperties().Where(property => property.PropertyType == typeof(double)))
                {
                    price.SetValue(record, double.NaN);
                }
            }

            foreach(IDefinitionRecord record in new IDefinitionRecord[] { jsonRecord, dbnRecord })
            {
                Assert.IsNull(record.TsReceivedUtc);
                Assert.IsNull(record.Expiration);
                Assert.IsNull(record.Activation);
                Assert.IsNull(record.MinPriceIncrement);
                Assert.IsNull(record.DisplayFactor);
                Assert.IsNull(record.HighLimitPrice);
                Assert.IsNull(record.LowLimitPrice);
                Assert.IsNull(record.MaxPriceVariation);
                Assert.IsNull(record.UnitOfMeasureQty);
                Assert.IsNull(record.StrikePrice);
                Assert.IsNull(record.TradingReferencePrice);
                Assert.IsNull(record.MinPriceIncrementAmount);
                Assert.IsNull(record.PriceRatio);
                Assert.IsNull(record.ContractMultiplier);
                Assert.IsNull(record.LegPrice);
                Assert.IsNull(record.LegDelta);
                Assert.IsNull(record.RawSymbol);
                Assert.IsNull(record.SettlementCurrency);
                Assert.IsNull(record.Exchange);
                Assert.IsNull(record.InstrumentClass);
                Assert.IsNull(record.Action);
                Assert.IsNull(record.LegSide);
                Assert.IsNull(record.LegInstrumentClass);
            }
        }

        [TestMethod]
        public void Header_UndefinedEventTime_ReadsAsNull()
        {
            // DBN decodes an undefined timestamp as DateTime.MinValue, JSON as null
            IRecord[] records = new IRecord[]
            {
                new BboRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new CbboRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new TcbboRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new TradeRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new OhlcvRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new StatisticsRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new MboRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new Mbp1RecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new Mbp10RecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new TbboRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new Cmbp1RecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new ImbalanceRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new StatusRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new DefinitionRecordJson { Header = new RecordHeaderJson { TsEventUtc = null } },
                new BboRecordDbn { TsEventUtc = DateTime.MinValue },
                new CbboRecordDbn { TsEventUtc = DateTime.MinValue },
                new TcbboRecordDbn { TsEventUtc = DateTime.MinValue },
                new TradeRecordDbn { TsEventUtc = DateTime.MinValue },
                new OhlcvRecordDbn { TsEventUtc = DateTime.MinValue },
                new StatisticsRecordDbn { TsEventUtc = DateTime.MinValue },
                new MboRecordDbn { TsEventUtc = DateTime.MinValue },
                new Mbp1RecordDbn { TsEventUtc = DateTime.MinValue },
                new Mbp10RecordDbn { TsEventUtc = DateTime.MinValue },
                new TbboRecordDbn { TsEventUtc = DateTime.MinValue },
                new Cmbp1RecordDbn { TsEventUtc = DateTime.MinValue },
                new ImbalanceRecordDbn { TsEventUtc = DateTime.MinValue },
                new StatusRecordDbn { TsEventUtc = DateTime.MinValue },
                new DefinitionRecordDbn { TsEventUtc = DateTime.MinValue },
            };

            foreach(IRecord record in records)
            {
                Assert.IsNull(record.TsEventUtc, record.GetType().Name);
            }
        }

        [TestMethod]
        public void UndefinedReceiveTime_ReadsAsNull()
        {
            // both encodings decode an undefined ts_recv as DateTime.MinValue
            Assert.IsNull(((IBboRecord)new BboRecordJson()).TsReceivedUtc);
            Assert.IsNull(((ICbboRecord)new CbboRecordJson()).TsReceivedUtc);
            Assert.IsNull(((ITcbboRecord)new TcbboRecordJson()).TsReceivedUtc);
            Assert.IsNull(((ITradeRecord)new TradeRecordJson()).TsReceivedUtc);
            Assert.IsNull(((IStatisticsRecord)new StatisticsRecordJson()).TsReceivedUtc);
            Assert.IsNull(((IBboRecord)new BboRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((ICbboRecord)new CbboRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((ITcbboRecord)new TcbboRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((ITradeRecord)new TradeRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((IStatisticsRecord)new StatisticsRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((IMboRecord)new MboRecordJson()).TsReceivedUtc);
            Assert.IsNull(((IMbp1Record)new Mbp1RecordJson()).TsReceivedUtc);
            Assert.IsNull(((IMbp10Record)new Mbp10RecordJson()).TsReceivedUtc);
            Assert.IsNull(((ITbboRecord)new TbboRecordJson()).TsReceivedUtc);
            Assert.IsNull(((ICmbp1Record)new Cmbp1RecordJson()).TsReceivedUtc);
            Assert.IsNull(((IImbalanceRecord)new ImbalanceRecordJson()).TsReceivedUtc);
            Assert.IsNull(((IStatusRecord)new StatusRecordJson()).TsReceivedUtc);
            Assert.IsNull(((IDefinitionRecord)new DefinitionRecordJson()).TsReceivedUtc);
            Assert.IsNull(((IMboRecord)new MboRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((IMbp1Record)new Mbp1RecordDbn()).TsReceivedUtc);
            Assert.IsNull(((IMbp10Record)new Mbp10RecordDbn()).TsReceivedUtc);
            Assert.IsNull(((ITbboRecord)new TbboRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((ICmbp1Record)new Cmbp1RecordDbn()).TsReceivedUtc);
            Assert.IsNull(((IImbalanceRecord)new ImbalanceRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((IStatusRecord)new StatusRecordDbn()).TsReceivedUtc);
            Assert.IsNull(((IDefinitionRecord)new DefinitionRecordDbn()).TsReceivedUtc);
        }

        [TestMethod]
        public void JsonRecord_SerializesOnlyItsOwnProperties()
        {
            // the interface members are explicit, so serializing a JSON record writes what it wrote before them
            string json = JsonSerializer.Serialize(new TradeRecordJson { Header = Header(RType.Mbp0), Symbol = "SPX" });

            using(JsonDocument document = JsonDocument.Parse(json))
            {
                string[] keys = document.RootElement.EnumerateObject().Select(property => property.Name).ToArray();
                CollectionAssert.AreEquivalent(
                    new[] { "hd", "price", "size", "action", "side", "flags", "depth", "ts_recv", "ts_in_delta", "sequence", "ts_out", "symbol" },
                    keys);
            }
        }

        [TestMethod]
        public void Header_MissingInJson_ReadsAsDefaults()
        {
            IRecord record = new OhlcvRecordJson();

            Assert.AreEqual(default(RType), record.RecordType);
            Assert.AreEqual((ushort)0, record.PublisherId);
            Assert.AreEqual(0u, record.InstrumentId);
            Assert.IsNull(record.TsEventUtc);
        }

        private static RecordHeaderJson Header(RType recordType)
        {
            return new RecordHeaderJson
            {
                RecordType = recordType,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
            };
        }

        private static Mbp1LevelJson JsonLevel(double bidPrice, double askPrice)
        {
            return new Mbp1LevelJson
            {
                BidPrice = bidPrice,
                AskPrice = askPrice,
                BidSize = 10,
                AskSize = 12,
                BidCount = 4,
                AskCount = 5,
            };
        }

        private static Mbp1LevelDbn DbnLevel(double bidPrice, double askPrice)
        {
            return new Mbp1LevelDbn
            {
                BidPrice = bidPrice,
                AskPrice = askPrice,
                BidSize = 10,
                AskSize = 12,
                BidCount = 4,
                AskCount = 5,
            };
        }

        private static DefinitionRecordJson DefinitionJson()
        {
            return new DefinitionRecordJson
            {
                Header = Header(RType.InstrumentDef),
                TsReceivedUtc = TsReceived,
                MinPriceIncrement = 0.25,
                DisplayFactor = 0.01,
                Expiration = Expiration,
                Activation = Activation,
                HighLimitPrice = 7000.5,
                LowLimitPrice = 6000.5,
                MaxPriceVariation = 300.0,
                UnitOfMeasureQty = 5.0,
                StrikePrice = 6600.0,
                RawSymbol = "ESZ6 C6600",
                Exchange = "XCME",
                Asset = "ES",
                Cfi = "OCAFPS",
                SecurityType = "OOF",
                InstrumentClass = "C",
                Action = "A",
                TradingReferencePrice = 6550.25,
                MinPriceIncrementAmount = 12.5,
                PriceRatio = 1.5,
                InstrumentAttributeValue = 11,
                UnderlyingId = 12,
                RawInstrumentId = 13,
                MarketDepthImplied = 14,
                MarketDepth = 15,
                MarketSegmentId = 16,
                MaxTradeVolume = 17,
                MinLotSize = 18,
                MinLotSizeBlock = 19,
                MinLotSizeRoundLot = 20,
                MinTradeVolume = 21,
                ContractMultiplier = 50.0,
                DecayQuantity = 22,
                OriginalContractSize = 23,
                TradingReferenceDate = 24,
                ApplId = 25,
                MaturityYear = 2026,
                DecayStartDate = 26,
                ChannelId = 27,
                Currency = "USD",
                SettlementCurrency = "EUR",
                SecuritySubType = "VT",
                Group = "EZ",
                UnitOfMeasure = "IPNT",
                Underlying = "ESZ6",
                StrikePriceCurrency = "CAD",
                MatchAlgorithm = "F",
                MdSecurityTradingStatus = 28,
                MainFraction = 29,
                PriceDisplayFormat = 30,
                SettlementPriceType = 31,
                SubFraction = 32,
                UnderlyingProduct = 33,
                MaturityMonth = 12,
                MaturityDay = 18,
                MaturityWeek = 3,
                UserDefinedInstrument = "N",
                ContractMultiplierUnit = 1,
                FlowScheduleType = -1,
                TickRule = 34,
                LegCount = 2,
                LegIndex = 1,
                LegInstrumentId = 35,
                LegRawSymbol = "ESZ6 P6600",
                LegInstrumentClass = "P",
                LegSide = "B",
                LegPrice = 12.75,
                LegDelta = -0.45,
                LegRatioPriceNumerator = 36,
                LegRatioPriceDenominator = 37,
                LegRatioQtyNumerator = 38,
                LegRatioQtyDenominator = 39,
                LegUnderlyingId = 40,
                Symbol = "ESZ6 C6600 requested",
            };
        }

        private static DefinitionRecordDbn DefinitionDbn()
        {
            return new DefinitionRecordDbn
            {
                RecordType = RType.InstrumentDef,
                PublisherId = 1,
                InstrumentId = 42,
                TsEventUtc = TsEvent,
                TsReceivedUtc = TsReceived,
                MinPriceIncrement = 0.25,
                DisplayFactor = 0.01,
                Expiration = Expiration,
                Activation = Activation,
                HighLimitPrice = 7000.5,
                LowLimitPrice = 6000.5,
                MaxPriceVariation = 300.0,
                UnitOfMeasureQty = 5.0,
                StrikePrice = 6600.0,
                RawSymbol = "ESZ6 C6600",
                Exchange = "XCME",
                Asset = "ES",
                Cfi = "OCAFPS",
                SecurityType = "OOF",
                InstrumentClass = 'C',
                Action = 'A',
                TradingReferencePrice = 6550.25,
                MinPriceIncrementAmount = 12.5,
                PriceRatio = 1.5,
                InstrumentAttributeValue = 11,
                UnderlyingId = 12,
                RawInstrumentId = 13,
                MarketDepthImplied = 14,
                MarketDepth = 15,
                MarketSegmentId = 16,
                MaxTradeVolume = 17,
                MinLotSize = 18,
                MinLotSizeBlock = 19,
                MinLotSizeRoundLot = 20,
                MinTradeVolume = 21,
                ContractMultiplier = 50.0,
                DecayQuantity = 22,
                OriginalContractSize = 23,
                TradingReferenceDate = 24,
                ApplId = 25,
                MaturityYear = 2026,
                DecayStartDate = 26,
                ChannelId = 27,
                Currency = "USD",
                SettlementCurrency = "EUR",
                SecuritySubType = "VT",
                Group = "EZ",
                UnitOfMeasure = "IPNT",
                Underlying = "ESZ6",
                StrikePriceCurrency = "CAD",
                MatchAlgorithm = 'F',
                MdSecurityTradingStatus = 28,
                MainFraction = 29,
                PriceDisplayFormat = 30,
                SettlementPriceType = 31,
                SubFraction = 32,
                UnderlyingProduct = 33,
                MaturityMonth = 12,
                MaturityDay = 18,
                MaturityWeek = 3,
                UserDefinedInstrument = 'N',
                ContractMultiplierUnit = 1,
                FlowScheduleType = -1,
                TickRule = 34,
                LegCount = 2,
                LegIndex = 1,
                LegInstrumentId = 35,
                LegRawSymbol = "ESZ6 P6600",
                LegInstrumentClass = 'P',
                LegSide = 'B',
                LegPrice = 12.75,
                LegDelta = -0.45,
                LegRatioPriceNumerator = 36,
                LegRatioPriceDenominator = 37,
                LegRatioQtyNumerator = 38,
                LegRatioQtyDenominator = 39,
                LegUnderlyingId = 40,
                Symbol = "ESZ6 C6600 requested",
            };
        }

        private static void AssertHeader(IRecord record, RType recordType, string symbol)
        {
            Assert.AreEqual(recordType, record.RecordType);
            Assert.AreEqual((ushort)1, record.PublisherId);
            Assert.AreEqual(42u, record.InstrumentId);
            Assert.AreEqual(TsEvent, record.TsEventUtc);
            Assert.AreEqual(symbol, record.Symbol);
        }
    }
}
