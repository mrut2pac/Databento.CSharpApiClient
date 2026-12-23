using System.IO;

using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

#pragma warning disable CS0618 // the obsolete names are what these tests check

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The earlier names of renamed public members still do what the new names do.
    /// </summary>
    [TestClass]
    public class RenamedMemberTests
    {
        [TestMethod]
        public void ImbalancePrices_SetByTheirEarlierNames_AreReadByBothNames()
        {
            ImbalanceRecordDbn record = new ImbalanceRecordDbn { ContBookClrPrice = 1.25, AuctInterestClrPrice = 2.5, IndMatchPrice = 3.75 };

            Assert.AreEqual(1.25, record.ContinuousBookClearingPrice);
            Assert.AreEqual(2.5, record.AuctionInterestClearingPrice);
            Assert.AreEqual(3.75, record.IndicativeMatchPrice);
            Assert.AreEqual(1.25, record.ContBookClrPrice);
            Assert.AreEqual(2.5, record.AuctInterestClrPrice);
            Assert.AreEqual(3.75, record.IndMatchPrice);
        }

        [TestMethod]
        public void HttpExceptionCreate_ReadsTheErrorCase()
        {
            DatabentoHttpException exception = DatabentoHttpException.Create(422, "{\"detail\":{\"case\":\"symbology_invalid_request\"}}");

            Assert.AreEqual(422, exception.StatusCode);
            Assert.AreEqual(DatabentoErrorCase.SymbologyInvalidRequest, exception.Code);
        }

        [TestMethod]
        public void MetadataFromBinaryReader_ReadsTheMetadata()
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream))
            {
                LiveStreamBuilder.Metadata(3).WriteToBinaryWriter(writer);
                writer.Flush();
                dbnStream.Position = 0;

                DbnMetadata metadata = DbnMetadata.FromBinaryReader(new BinaryReader(dbnStream));

                Assert.AreEqual(3, metadata.Version);
                Assert.AreEqual(LiveStreamBuilder.Metadata(3).Dataset, metadata.Dataset);
            }
        }
    }
}
