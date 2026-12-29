using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// When a quote's totals are reset: the ready-made resets over a week, holidays, clock changes, and the totals added up across them. Every price and size is invented.
    /// </summary>
    [TestClass]
    public class TotalsResetsTests
    {
        // =====================================================================
        // The ready-made ones, 2026-12-14 being a Monday
        // =====================================================================

        [DataTestMethod]
        [DataRow("2026-12-14T22:59:59Z", "2026-12-13T23:00:00Z")]
        [DataRow("2026-12-14T23:00:00Z", "2026-12-14T23:00:00Z")]
        [DataRow("2026-12-18T12:00:00Z", "2026-12-17T23:00:00Z")]
        [DataRow("2026-12-19T12:00:00Z", "2026-12-17T23:00:00Z")]
        [DataRow("2026-12-20T22:59:59Z", "2026-12-17T23:00:00Z")]
        [DataRow("2026-12-20T23:00:00Z", "2026-12-20T23:00:00Z")]
        public void CmeGlobex_LastResetOverAWeek(string time, string expectedReset)
        {
            Assert.AreEqual(Utc(expectedReset), Prices(TotalsResets.CmeGlobex).LastAt(Utc(time)));
            Assert.AreEqual(Utc(expectedReset), Volume(TotalsResets.CmeGlobex).LastAt(Utc(time)));
        }

        [DataTestMethod]
        [DataRow("2026-12-15T09:00:00Z", "2026-12-15T09:00:00Z", "2026-12-15T09:00:00Z")]
        [DataRow("2026-12-15T14:29:59Z", "2026-12-15T09:00:00Z", "2026-12-15T09:00:00Z")]
        [DataRow("2026-12-15T14:30:00Z", "2026-12-15T14:30:00Z", "2026-12-15T09:00:00Z")]
        [DataRow("2026-12-16T08:59:59Z", "2026-12-15T14:30:00Z", "2026-12-15T09:00:00Z")]
        [DataRow("2026-12-20T15:00:00Z", "2026-12-18T14:30:00Z", "2026-12-18T09:00:00Z")]
        public void UsEquities_PricesAndVolumeHaveTheirOwnResets(string time, string expectedPriceReset, string expectedVolumeReset)
        {
            Assert.AreEqual(Utc(expectedPriceReset), Prices(TotalsResets.UsEquities).LastAt(Utc(time)));
            Assert.AreEqual(Utc(expectedVolumeReset), Volume(TotalsResets.UsEquities).LastAt(Utc(time)));
        }

        [TestMethod]
        public void ReadyMade_TimesOfAWeek()
        {
            AssertWeek(TotalsResets.CmeGlobex, "Sun 17:00|Mon 17:00|Tue 17:00|Wed 17:00|Thu 17:00", null);
            AssertWeek(
                TotalsResets.UsEquities,
                "Mon 04:00 09:30|Tue 04:00 09:30|Wed 04:00 09:30|Thu 04:00 09:30|Fri 04:00 09:30",
                "Mon 04:00|Tue 04:00|Wed 04:00|Thu 04:00|Fri 04:00");
            AssertWeek(
                TotalsResets.UsEquitiesOvernight,
                "Sun 21:00|Mon 21:00 04:00 09:30|Tue 21:00 04:00 09:30|Wed 21:00 04:00 09:30|Thu 21:00 04:00 09:30|Fri 04:00 09:30",
                "Sun 21:00|Mon 21:00|Tue 21:00|Wed 21:00|Thu 21:00");
            AssertWeek(
                TotalsResets.UsOptions,
                "Sun 20:15|Mon 20:15 09:30|Tue 20:15 09:30|Wed 20:15 09:30|Thu 20:15 09:30|Fri 09:30",
                "Sun 20:15|Mon 20:15|Tue 20:15|Wed 20:15|Thu 20:15");
            AssertWeek(TotalsResets.UsIndices, "Mon 00:00 09:30|Tue 00:00 09:30|Wed 00:00 09:30|Thu 00:00 09:30|Fri 00:00 09:30", null);
            AssertWeek(TotalsResets.UtcMidnight, "Sun 00:00|Mon 00:00|Tue 00:00|Wed 00:00|Thu 00:00|Fri 00:00|Sat 00:00", null);
        }

        [TestMethod]
        public void DefaultFor_EveryDatasetHasOne()
        {
            Assert.AreSame(TotalsResets.CmeGlobex, TotalsResets.DefaultFor(Datasets.GlbxMdp3));
            Assert.AreSame(TotalsResets.UsOptions, TotalsResets.DefaultFor(Datasets.OpraPillar));
            Assert.AreSame(TotalsResets.UsIndices, TotalsResets.DefaultFor(Datasets.DbixCore));
            Assert.AreSame(TotalsResets.UsEquitiesOvernight, TotalsResets.DefaultFor(Datasets.OceaMemoir));
            Assert.AreSame(TotalsResets.UsEquities, TotalsResets.DefaultFor(Datasets.XnasItch));
            Assert.AreSame(TotalsResets.UsEquities, TotalsResets.DefaultFor(Datasets.EqusMini));
            Assert.AreSame(TotalsResets.UtcMidnight, TotalsResets.DefaultFor(Datasets.XeurEobi));
            Assert.AreSame(TotalsResets.UtcMidnight, TotalsResets.DefaultFor("NEW.DATASET"));
        }

        // =====================================================================
        // Time zones where .NET knows only their Windows names
        // =====================================================================

        [DataTestMethod]
        [DataRow("America/New_York", "Eastern Standard Time")]
        [DataRow("America/Chicago", "Central Standard Time")]
        [DataRow("UTC", "UTC")]
        public void FindTimeZone_OnlyWindowsNamesKnown_FindsTheSameZone(string timeZoneId, string expectedTimeZoneId)
        {
            Assert.AreEqual(expectedTimeZoneId, TotalsResets.FindTimeZone(timeZoneId, FindByWindowsNameOnly).Id);
        }

        [TestMethod]
        public void FindTimeZone_NoWindowsNameKept_Throws()
        {
            Assert.ThrowsException<TimeZoneNotFoundException>(() => TotalsResets.FindTimeZone("Europe/Berlin", FindByWindowsNameOnly));
        }

        [TestMethod]
        public void FindTimeZone_TheNameIsKnown_IsAskedForAlone()
        {
            List<string> askedTimeZoneIds = new List<string>();

            TotalsResets.FindTimeZone("America/Chicago", timeZoneId =>
            {
                askedTimeZoneIds.Add(timeZoneId);
                return TimeZoneInfo.Utc;
            });

            CollectionAssert.AreEqual(new[] { "America/Chicago" }, askedTimeZoneIds);
        }

        // =====================================================================
        // Clock changes, holidays, a caller's own
        // =====================================================================

        [TestMethod]
        public void ClockChange_KeepsTheLocalTime()
        {
            // Chicago is at UTC-6 until 2026-03-08 and at UTC-5 until 2026-11-01
            ResetSchedule schedule = Prices(TotalsResets.CmeGlobex);
            Assert.AreEqual(Utc("2026-03-05T23:00:00Z"), schedule.LastAt(Utc("2026-03-08T21:59:59Z")));
            Assert.AreEqual(Utc("2026-03-08T22:00:00Z"), schedule.LastAt(Utc("2026-03-08T22:00:00Z")));
            Assert.AreEqual(Utc("2026-10-29T22:00:00Z"), schedule.LastAt(Utc("2026-11-01T22:59:59Z")));
            Assert.AreEqual(Utc("2026-11-01T23:00:00Z"), schedule.NextAfter(Utc("2026-10-30T12:00:00Z")));
        }

        [TestMethod]
        public void ResetInAClockChange_AfterTheGap_AndTheFirstOfTwo()
        {
            TotalsResets resets = new TotalsResets("America/New_York", new[] { new DailyReset(new TimeOnly(2, 30)) }, new[] { new DailyReset(new TimeOnly(1, 30)) });

            // 02:30 is skipped on 2026-03-08, when 02:00 becomes 03:00, and 01:30 comes twice on 2026-11-01
            Assert.AreEqual(Utc("2026-03-08T07:00:00Z"), Prices(resets).LastAt(Utc("2026-03-08T12:00:00Z")));
            Assert.AreEqual(Utc("2026-11-01T05:30:00Z"), Volume(resets).LastAt(Utc("2026-11-01T12:00:00Z")));
        }

        [TestMethod]
        public void OwnCalendar_SkipsAHoliday()
        {
            DateOnly eveOfTheHoliday = new DateOnly(2026, 12, 24);
            OwnResets resets = new OwnResets(date => date == eveOfTheHoliday ? Array.Empty<TimeOnly>() : TotalsResets.CmeGlobex.GetPriceResets(date));

            Assert.AreEqual(Utc("2026-12-23T23:00:00Z"), Prices(resets).LastAt(Utc("2026-12-25T12:00:00Z")));
            Assert.AreEqual(Utc("2026-12-24T23:00:00Z"), Prices(TotalsResets.CmeGlobex).LastAt(Utc("2026-12-25T12:00:00Z")));
        }

        [TestMethod]
        public void OwnCalendar_WithoutAResetInAWeek_HasNone()
        {
            ResetSchedule schedule = Prices(new OwnResets(date => date == new DateOnly(2026, 12, 1) ? new[] { new TimeOnly(17, 0) } : Array.Empty<TimeOnly>()));

            Assert.AreEqual(Utc("2026-12-01T23:00:00Z"), schedule.LastAt(Utc("2026-12-08T23:00:00Z")));
            Assert.IsNull(schedule.LastAt(Utc("2026-12-09T23:00:00Z")));
            Assert.IsNull(schedule.NextAfter(Utc("2026-12-01T23:00:00Z")));
        }

        [TestMethod]
        public void OwnCalendar_NullOrAPartOfASecond_Throws()
        {
            Assert.ThrowsException<InvalidOperationException>(() => Prices(new OwnResets(date => null)).LastAt(Utc("2026-12-08T23:00:00Z")));
            Assert.ThrowsException<InvalidOperationException>(() => Prices(new OwnResets(date => new[] { new TimeOnly(9, 30, 0, 500) })).LastAt(Utc("2026-12-08T23:00:00Z")));
        }

        [TestMethod]
        public void Constructors_RefuseWhatCannotBe()
        {
            DailyReset reset = new DailyReset(new TimeOnly(9, 30));
            Assert.ThrowsException<ArgumentException>(() => new DailyReset(new TimeOnly(9, 30, 0, 1)));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DailyReset(new TimeOnly(9, 30), (DayOfWeek)7, DayOfWeek.Friday));
            Assert.ThrowsException<ArgumentException>(() => new TotalsResets("UTC", Array.Empty<DailyReset>(), new[] { reset }));
            Assert.ThrowsException<ArgumentException>(() => new TotalsResets("UTC", new[] { reset }, Array.Empty<DailyReset>()));
            Assert.ThrowsException<ArgumentNullException>(() => new TotalsResets("UTC", new[] { reset }, null));
            Assert.ThrowsException<ArgumentNullException>(() => new TotalsResets("UTC", new DailyReset[] { null }, new[] { reset }));
            Assert.ThrowsException<TimeZoneNotFoundException>(() => new TotalsResets("America/Nowhere", new[] { reset }, new[] { reset }));
        }

        [TestMethod]
        public void DailyReset_DaysMayGoOverTheWeekend()
        {
            DailyReset reset = new DailyReset(TimeOnly.MinValue, DayOfWeek.Friday, DayOfWeek.Monday);

            CollectionAssert.AreEqual(
                new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Friday, DayOfWeek.Saturday },
                Enum.GetValues<DayOfWeek>().Where(reset.IsOn).ToArray());
        }

        // =====================================================================
        // Totals
        // =====================================================================

        [TestMethod]
        public void Totals_AddUpBars()
        {
            QuoteTotals totals = Totals(TotalsResets.CmeGlobex, "2026-12-15T18:00:00Z");
            Assert.IsNull(totals.Open);
            Assert.AreEqual(0, totals.Volume);

            totals.Add(Utc("2026-12-15T18:00:00Z"), 100.25, 100.5, 100, 40);
            totals.Add(Utc("2026-12-15T18:00:01Z"), 100.5, 100.75, 100.25, 25);
            totals.Add(Utc("2026-12-15T18:00:03Z"), 100, 100.25, 99.75, 10);

            AssertTotals(totals, 100.25, 100.75, 99.75, 75);
            Assert.AreEqual(Utc("2026-12-14T23:00:00Z"), totals.PriceTotalsSince);
        }

        [TestMethod]
        public void Totals_ReplayOfAStock_PricesFromTheOpenAndVolumeFromThePreMarket()
        {
            // subscribed at 10:00 New York time
            QuoteTotals totals = Totals(TotalsResets.UsEquities, "2026-12-15T15:00:00Z");
            Assert.AreEqual(Utc("2026-12-15T09:00:00Z"), totals.EarliestReset);

            totals.Add(Utc("2026-12-15T09:00:00Z"), 50, 90, 10, 5);
            totals.Add(Utc("2026-12-15T14:29:59Z"), 50, 90, 10, 7);
            totals.Add(Utc("2026-12-15T14:30:00Z"), 51, 52, 50.5, 100);

            AssertTotals(totals, 51, 52, 50.5, 112);
        }

        [TestMethod]
        public void Totals_OnlyThePricesReset_AndALateBarCountsInTheVolumeOnly()
        {
            QuoteTotals totals = Totals(TotalsResets.UsEquities, "2026-12-15T14:00:00Z");
            totals.Add(Utc("2026-12-15T14:29:58Z"), 50, 90, 10, 5);

            totals.AdvanceTo(Utc("2026-12-15T14:30:00Z"));
            Assert.IsNull(totals.High);
            Assert.AreEqual(5, totals.Volume);

            totals.Add(Utc("2026-12-15T14:29:59Z"), 50, 90, 10, 7);
            Assert.IsNull(totals.High);
            Assert.AreEqual(12, totals.Volume);

            totals.Add(Utc("2026-12-15T14:30:00Z"), 51, 52, 50.5, 100);
            AssertTotals(totals, 51, 52, 50.5, 112);
        }

        [TestMethod]
        public void Totals_IncompleteUntilBothWereReset()
        {
            QuoteTotals totals = Totals(TotalsResets.UsEquities, "2026-12-15T14:00:00Z");
            Assert.IsFalse(totals.IsComplete);

            totals.AdvanceTo(Utc("2026-12-15T14:30:00Z"));
            Assert.IsFalse(totals.IsComplete);

            // the volume's reset comes the next morning, and the prices have had theirs
            totals.Add(Utc("2026-12-16T09:00:01Z"), 60, 61, 59, 3);
            Assert.IsTrue(totals.IsComplete);
            AssertTotals(totals, 60, 61, 59, 3);
        }

        [DataTestMethod]
        [DataRow(90, 110, 80, 90, 110, 80)]
        [DataRow(100, 101, 99.5, 100, 103, 99.5)]
        [DataRow(101, 101.5, 101, 101, 103, 100.5)]
        public void Totals_WithTheirEarlierPart_AreThoseOfTheWholeDay(double earlierOpen, double earlierHigh, double earlierLow, double open, double high, double low)
        {
            QuoteTotals totals = Totals(TotalsResets.CmeGlobex, "2026-12-15T18:00:00Z");
            totals.Add(Utc("2026-12-15T18:00:00Z"), 102, 103, 100.5, 40);
            QuoteTotals earlier = Totals(TotalsResets.CmeGlobex, "2026-12-15T17:59:58Z");
            earlier.Add(Utc("2026-12-15T17:59:59Z"), earlierOpen, earlierHigh, earlierLow, 500);

            Assert.IsFalse(totals.IsComplete);
            totals.AddEarlier(earlier);
            Assert.IsTrue(totals.IsComplete);
            AssertTotals(totals, open, high, low, 540);
        }

        [TestMethod]
        public void Totals_WithAnEmptyPart_AreThoseOfTheOther()
        {
            QuoteTotals totals = Totals(TotalsResets.CmeGlobex, "2026-12-15T18:00:00Z");
            totals.Add(Utc("2026-12-15T18:00:00Z"), 102, 103, 100.5, 40);
            totals.AddEarlier(Totals(TotalsResets.CmeGlobex, "2026-12-15T17:59:58Z"));
            AssertTotals(totals, 102, 103, 100.5, 40);

            QuoteTotals emptyTotals = Totals(TotalsResets.CmeGlobex, "2026-12-15T18:00:00Z");
            emptyTotals.AddEarlier(totals);
            AssertTotals(emptyTotals, 102, 103, 100.5, 40);
        }

        [TestMethod]
        public void Totals_ResetSince_DoNotCountTheEarlierPart()
        {
            // the prices are reset at the open, and the volume is not
            QuoteTotals totals = Totals(TotalsResets.UsEquities, "2026-12-15T14:29:59Z");
            totals.Add(Utc("2026-12-15T14:30:00Z"), 51, 52, 50.5, 100);
            QuoteTotals earlier = Totals(TotalsResets.UsEquities, "2026-12-15T14:29:57Z");
            earlier.Add(Utc("2026-12-15T14:29:58Z"), 50, 90, 10, 7);
            totals.AddEarlier(earlier);
            Assert.IsTrue(totals.IsComplete);
            AssertTotals(totals, 51, 52, 50.5, 107);

            // both are, the next morning
            totals.Add(Utc("2026-12-16T14:30:00Z"), 60, 61, 59, 3);
            totals.AddEarlier(earlier);
            AssertTotals(totals, 60, 61, 59, 3);
        }

        [TestMethod]
        public void Totals_WithoutANextReset_GoOn()
        {
            QuoteTotals totals = Totals(
                new OwnResets(date => date == new DateOnly(2026, 12, 1) || date == new DateOnly(2026, 12, 15) ? new[] { new TimeOnly(17, 0) } : Array.Empty<TimeOnly>()),
                "2026-12-02T12:00:00Z");

            totals.Add(Utc("2026-12-10T12:00:00Z"), 1, 2, 1, 3);
            Assert.AreEqual(3, totals.Volume);

            totals.Add(Utc("2026-12-15T23:00:00Z"), 5, 5, 5, 4);
            AssertTotals(totals, 5, 5, 5, 4);
        }

        [TestMethod]
        public void Totals_WithoutALastReset_Throws()
        {
            Assert.ThrowsException<InvalidOperationException>(() => Totals(new OwnResets(date => Array.Empty<TimeOnly>()), "2026-12-15T14:00:00Z"));
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        /// <summary>
        /// Finds time zones as .NET does on Windows without ICU: an IANA name is not found.
        /// </summary>
        private static TimeZoneInfo FindByWindowsNameOnly(string timeZoneId)
        {
            return timeZoneId.Contains('/')
                ? throw new TimeZoneNotFoundException(timeZoneId)
                : TimeZoneInfo.CreateCustomTimeZone(timeZoneId, TimeSpan.Zero, timeZoneId, timeZoneId);
        }

        private static DateTime Utc(string time)
        {
            return DateTime.Parse(time, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
        }

        private static ResetSchedule Prices(ITotalsResets resets)
        {
            return new ResetSchedule(resets.TimeZone, resets.GetPriceResets);
        }

        private static ResetSchedule Volume(ITotalsResets resets)
        {
            return new ResetSchedule(resets.TimeZone, resets.GetVolumeResets);
        }

        private static QuoteTotals Totals(ITotalsResets resets, string time)
        {
            return new QuoteTotals(Prices(resets), Volume(resets), Utc(time));
        }

        private static void AssertTotals(QuoteTotals totals, double open, double high, double low, long volume)
        {
            Assert.AreEqual(open, totals.Open);
            Assert.AreEqual(high, totals.High);
            Assert.AreEqual(low, totals.Low);
            Assert.AreEqual(volume, totals.Volume);
        }

        /// <summary>
        /// Compares the resets of the week from Sunday 2026-12-13; without volume times, the volume's are to be the prices'.
        /// </summary>
        private static void AssertWeek(ITotalsResets resets, string priceTimes, string volumeTimes)
        {
            Assert.AreEqual(priceTimes, WeekOf(resets.GetPriceResets));
            Assert.AreEqual(volumeTimes ?? priceTimes, WeekOf(resets.GetVolumeResets));
        }

        private static string WeekOf(Func<DateOnly, IReadOnlyList<TimeOnly>> getResets)
        {
            DateOnly sunday = new DateOnly(2026, 12, 13);
            return string.Join(
                "|",
                Enumerable.Range(0, 7)
                    .Select(sunday.AddDays)
                    .Where(date => getResets(date).Count > 0)
                    .Select(date => date.ToString("ddd", CultureInfo.InvariantCulture) + " " + string.Join(" ", getResets(date).Select(time => time.ToString("HH:mm", CultureInfo.InvariantCulture)))));
        }

        /// <summary>
        /// A caller's own resets, in Chicago time, the same for the prices and the volume.
        /// </summary>
        private sealed class OwnResets : ITotalsResets
        {
            private readonly Func<DateOnly, IReadOnlyList<TimeOnly>> getResets;

            public OwnResets(Func<DateOnly, IReadOnlyList<TimeOnly>> getResets)
            {
                this.getResets = getResets;
            }

            public TimeZoneInfo TimeZone => TotalsResets.CmeGlobex.TimeZone;

            public IReadOnlyList<TimeOnly> GetPriceResets(DateOnly date)
            {
                return this.getResets(date);
            }

            public IReadOnlyList<TimeOnly> GetVolumeResets(DateOnly date)
            {
                return this.getResets(date);
            }
        }
    }
}
