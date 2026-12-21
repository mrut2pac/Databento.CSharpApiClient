using System;
using System.Linq;
using System.Reflection;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The Historical API's clients and options carry "Historical" in their names, beside the live client's: the names they had before 4.0 are gone.
    /// </summary>
    [TestClass]
    public class HistoricalNamingTests
    {
        private static readonly Assembly Library = typeof(DatabentoHistoricalOptions).Assembly;

        [TestMethod]
        [DataRow("DatabentoHistoricalClient")]
        [DataRow("DatabentoHistoricalJsonClient")]
        public void HistoricalClients_TakeHistoricalOptions(string name)
        {
            Type client = Library.GetType("Databento.CSharpApiClient." + name);

            Assert.IsNotNull(client, name + " does not exist.");
            Assert.AreEqual(typeof(DatabentoHistoricalOptions), client.GetConstructors().Single().GetParameters()[0].ParameterType);
        }

        [TestMethod]
        [DataRow("DatabentoOptions")]
        [DataRow("DatabentoClient")]
        [DataRow("DatabentoJsonClient")]
        public void NamesBefore4_AreGone(string name)
        {
            Assert.IsNull(Library.GetType("Databento.CSharpApiClient." + name));
        }
    }
}
