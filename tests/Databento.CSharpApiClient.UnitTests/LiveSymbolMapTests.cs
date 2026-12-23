using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The live symbol map gives each instrument the contract's raw symbol from the symbol-mapping records, the latest mapping of an instrument winning.
    /// </summary>
    [TestClass]
    public class LiveSymbolMapTests
    {
        [TestMethod]
        public void Find_Unmapped_IsNull()
        {
            Assert.IsNull(new LiveSymbolMap().Find(42005347));
        }

        [TestMethod]
        public void Apply_ParentMapping_MapsTheContract()
        {
            LiveSymbolMap symbolMap = new LiveSymbolMap();

            symbolMap.Apply(Mapping(42005347, DbnSType.Parent, "ES.FUT", "ESZ6"));

            Assert.AreEqual("ESZ6", symbolMap.Find(42005347));
        }

        [TestMethod]
        public void Apply_SameIdAgain_LatestWins()
        {
            LiveSymbolMap symbolMap = new LiveSymbolMap();

            symbolMap.Apply(Mapping(42005347, DbnSType.RawSymbol, "ESZ6", "ESZ6"));
            symbolMap.Apply(Mapping(42005347, DbnSType.RawSymbol, "ESH7", "ESH7"));

            Assert.AreEqual("ESH7", symbolMap.Find(42005347));
        }

        [TestMethod]
        public void Apply_ManyContracts_EachKeepsItsOwn()
        {
            LiveSymbolMap symbolMap = new LiveSymbolMap();

            symbolMap.Apply(Mapping(1, DbnSType.Parent, "ES.FUT", "ESH7"));
            symbolMap.Apply(Mapping(2, DbnSType.Parent, "ES.FUT", "ESM7"));
            symbolMap.Apply(Mapping(3, DbnSType.Parent, "ES.FUT", "ESU7"));

            Assert.AreEqual("ESH7", symbolMap.Find(1));
            Assert.AreEqual("ESM7", symbolMap.Find(2));
            Assert.AreEqual("ESU7", symbolMap.Find(3));
        }

        internal static SymbolMappingRecordDbn Mapping(uint instrumentId, DbnSType stypeIn, string inputSymbol, string rawSymbol)
        {
            return new SymbolMappingRecordDbn
            {
                RecordType = RType.SymbolMapping,
                InstrumentId = instrumentId,
                STypeIn = stypeIn,
                STypeInSymbol = inputSymbol,
                STypeOut = DbnSType.RawSymbol,
                STypeOutSymbol = rawSymbol,
            };
        }
    }
}
