using System;
using System.Reflection;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The copy each client takes of its options: every property, found by reflection, so an option added later is copied too, and a change made to the caller's options after the copy does
    /// not reach it.
    /// </summary>
    [TestClass]
    public class OptionsCloneTests
    {
        [TestMethod]
        public void HistoricalOptions_Clone_CopiesEveryProperty()
        {
            DatabentoHistoricalOptions options = WithEveryPropertyChanged(new DatabentoHistoricalOptions());

            AssertCopied(options, options.Clone());
        }

        [TestMethod]
        public void LiveOptions_Clone_CopiesEveryProperty()
        {
            DatabentoLiveOptions options = WithEveryPropertyChanged(new DatabentoLiveOptions());

            AssertCopied(options, options.Clone());
        }

        [TestMethod]
        public void HistoricalOptions_ChangedAfterTheClone_LeaveTheCloneAlone()
        {
            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions { ApiKey = "databento-fake-key", MaxRetries = 3 };
            DatabentoHistoricalOptions clone = options.Clone();

            options.MaxRetries = 0;

            Assert.AreEqual(3, clone.MaxRetries);
        }

        /// <summary>
        /// Sets every public property to a value its default is not, by its type, so a property the clone leaves out shows as a difference.
        /// </summary>
        private static T WithEveryPropertyChanged<T>(T options)
        {
            foreach(PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                object value = type == typeof(string) ? "changed-" + property.Name
                    : type == typeof(int) ? 4242
                    : type == typeof(bool) ? !(bool)property.GetValue(options)
                    : type == typeof(TimeSpan) ? TimeSpan.FromSeconds(4242)
                    : type == typeof(Uri) ? new Uri("https://changed.example/" + property.Name + "/")
                    : type.IsEnum ? Enum.GetValues(type).GetValue(Enum.GetValues(type).Length - 1)
                    : throw new AssertFailedException("The test does not know how to change " + property.Name + " of type " + type + "; teach it, and check Clone copies it.");
                property.SetValue(options, value);
                Assert.AreEqual(value, property.GetValue(options), property.Name + " did not take the changed value.");
            }

            return options;
        }

        private static void AssertCopied<T>(T options, T clone)
        {
            Assert.AreNotSame(options, clone);
            foreach(PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                Assert.AreEqual(property.GetValue(options), property.GetValue(clone), property.Name + " was not copied.");
            }
        }
    }
}
