using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The quotes that wait for a stream's reader: their order, and which are dropped. Every quote is told by its invented last price.
    /// </summary>
    [TestClass]
    public class QuoteQueuesTests
    {
        [TestMethod]
        public void TryTake_GivesTheQuotesOfAllSymbolsInTheOrderTheyCame()
        {
            QuoteQueues quoteQueues = new QuoteQueues(null);
            Publish(quoteQueues, "ES", 1);
            Publish(quoteQueues, "NQ", 2);
            Publish(quoteQueues, "ES", 3);
            Publish(quoteQueues, "ES", 4);
            Publish(quoteQueues, "NQ", 5);
            CollectionAssert.AreEqual(new double[] { 1, 2, 3, 4, 5 }, TakeAll(quoteQueues));
            Assert.AreEqual(0, quoteQueues.DroppedCount);
        }

        [TestMethod]
        public void FullQueue_DropsItsOwnOldest_AndNoOtherSymbols()
        {
            QuoteQueues quoteQueues = new QuoteQueues(3);
            Publish(quoteQueues, "ZB", 1);
            for(int i = 2; i <= 11; ++i)
            {
                Publish(quoteQueues, "ES", i);
            }

            CollectionAssert.AreEqual(new double[] { 1, 9, 10, 11 }, TakeAll(quoteQueues));
            Assert.AreEqual(7, quoteQueues.DroppedCount);
        }

        [TestMethod]
        public void MaximumOfOne_KeepsTheLatestOfEach()
        {
            QuoteQueues quoteQueues = new QuoteQueues(1);
            Publish(quoteQueues, "ES", 1);
            Publish(quoteQueues, "NQ", 2);
            Publish(quoteQueues, "ES", 3);
            CollectionAssert.AreEqual(new double[] { 2, 3 }, TakeAll(quoteQueues));
        }

        [TestMethod]
        public void NoMaximum_DropsNothing()
        {
            QuoteQueues quoteQueues = new QuoteQueues(null);
            for(int i = 0; i < 5000; ++i)
            {
                Publish(quoteQueues, "ES", i);
            }

            CollectionAssert.AreEqual(Enumerable.Range(0, 5000).Select(i => (double)i).ToArray(), TakeAll(quoteQueues));
            Assert.AreEqual(0, quoteQueues.DroppedCount);
        }

        [TestMethod]
        public void Removed_ItsQuotesAreNotGiven()
        {
            QuoteQueues quoteQueues = new QuoteQueues(null);
            Publish(quoteQueues, "ES", 1);
            Publish(quoteQueues, "NQ", 2);
            quoteQueues.Remove("ES");
            CollectionAssert.AreEqual(new double[] { 2 }, TakeAll(quoteQueues));
        }

        [TestMethod]
        public async Task End_IsToldOnceTheQuotesAreTaken_AndABeginForgetsIt()
        {
            QuoteQueues quoteQueues = new QuoteQueues(null);
            Task waiting = quoteQueues.WaitAsync();
            Assert.IsFalse(waiting.IsCompleted);
            Publish(quoteQueues, "ES", 1);
            await waiting.WaitAsync(TimeSpan.FromSeconds(5));

            NotSupportedException failure = new NotSupportedException();
            quoteQueues.End(failure);
            Assert.IsTrue(quoteQueues.TryTake(out Quote quote, out Exception endFailure));
            Assert.IsNull(endFailure);
            Assert.IsFalse(quoteQueues.TryTake(out quote, out endFailure));
            Assert.AreSame(failure, endFailure);
            Assert.IsTrue(quoteQueues.WaitAsync().IsCompleted);

            quoteQueues.Begin();
            Assert.IsFalse(quoteQueues.TryTake(out quote, out endFailure));
            Assert.IsNull(endFailure);
        }

        private static void Publish(QuoteQueues quoteQueues, string symbol, double last)
        {
            quoteQueues.Publish(symbol, new Quote { Symbol = symbol, Last = last });
        }

        private static double[] TakeAll(QuoteQueues quoteQueues)
        {
            List<double> prices = new List<double>();
            while(quoteQueues.TryTake(out Quote quote, out _))
            {
                prices.Add(quote.Last.Value);
            }

            return prices.ToArray();
        }
    }
}
