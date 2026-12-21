using System;
using System.Linq;
using System.Reflection;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The historical clients take <see cref="DatabentoHistoricalOptions"/>, named <c>DatabentoOptions</c> before 4.0, a name that is gone.
    /// </summary>
    [TestClass]
    public class HistoricalOptionsTests
    {
        [TestMethod]
        public void HistoricalClients_TakeHistoricalOptions()
        {
            foreach(Type client in new[] { typeof(DatabentoClient), typeof(DatabentoJsonClient) })
            {
                ConstructorInfo constructor = client.GetConstructors().Single();
                Assert.AreEqual(typeof(DatabentoHistoricalOptions), constructor.GetParameters()[0].ParameterType, client.Name);
            }
        }

        [TestMethod]
        public void DatabentoOptions_IsGone()
        {
            Assert.IsNull(typeof(DatabentoClient).Assembly.GetType("Databento.CSharpApiClient.DatabentoOptions"));
        }
    }
}
