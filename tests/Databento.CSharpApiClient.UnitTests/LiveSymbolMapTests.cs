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
            LiveSymbolMap map = new LiveSymbolMap();

            map.Apply(Mapping(42005347, DbnSType.Parent, "ES.FUT", "ESZ6"));

            Assert.AreEqual("ESZ6", map.Find(42005347));
        }

        [TestMethod]
        public void Apply_SameIdAgain_LatestWins()
        {
            LiveSymbolMap map = new LiveSymbolMap();

            map.Apply(Mapping(42005347, DbnSType.RawSymbol, "ESZ6", "ESZ6"));
            map.Apply(Mapping(42005347, DbnSType.RawSymbol, "ESH7", "ESH7"));

            Assert.AreEqual("ESH7", map.Find(42005347));
        }

        [TestMethod]
        public void Apply_ManyContracts_EachKeepsItsOwn()
        {
            LiveSymbolMap map = new LiveSymbolMap();

            map.Apply(Mapping(1, DbnSType.Parent, "ES.FUT", "ESH7"));
            map.Apply(Mapping(2, DbnSType.Parent, "ES.FUT", "ESM7"));
            map.Apply(Mapping(3, DbnSType.Parent, "ES.FUT", "ESU7"));

            Assert.AreEqual("ESH7", map.Find(1));
            Assert.AreEqual("ESM7", map.Find(2));
            Assert.AreEqual("ESU7", map.Find(3));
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
