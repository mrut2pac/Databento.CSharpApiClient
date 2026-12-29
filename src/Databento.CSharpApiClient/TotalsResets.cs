using System;
using System.Collections.Generic;
using System.Linq;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Resets of a quote's totals at the same times every week. The ready-made ones serve the common markets and are the datasets' defaults; make another for other times. None of them knows
    /// holidays: on one the totals are reset and stay empty until something trades. Implement <see cref="ITotalsResets"/> for a calendar with holidays.
    /// </summary>
    public sealed class TotalsResets : ITotalsResets
    {
        private const string NewYork = "America/New_York";
        private const string Chicago = "America/Chicago";

        private readonly DailyReset[] priceResets;
        private readonly DailyReset[] volumeResets;

        /// <summary>
        /// Initializes resets in a time zone.
        /// </summary>
        /// <param name="timeZoneId">Time zone, such as <c>America/New_York</c>, as <see cref="TimeZoneInfo.FindSystemTimeZoneById"/> takes it. An application on Windows that runs without ICU, as with
        /// <c>System.Globalization.UseNls</c>, knows zones by their Windows names only; <c>America/New_York</c> and <c>America/Chicago</c> are found there too.</param>
        /// <param name="priceResets">Resets of the open, high and low, at least one.</param>
        /// <param name="volumeResets">Resets of the volume, at least one.</param>
        /// <exception cref="ArgumentNullException">An argument, or a reset in a list, is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A list is empty.</exception>
        /// <exception cref="TimeZoneNotFoundException">The system does not know the time zone.</exception>
        public TotalsResets(string timeZoneId, IReadOnlyList<DailyReset> priceResets, IReadOnlyList<DailyReset> volumeResets)
        {
            ArgumentNullException.ThrowIfNull(timeZoneId);
            this.TimeZone = FindTimeZone(timeZoneId, TimeZoneInfo.FindSystemTimeZoneById);
            this.priceResets = CopyOf(priceResets, nameof(priceResets));
            this.volumeResets = CopyOf(volumeResets, nameof(volumeResets));
        }

        /// <summary>
        /// Gets the resets of CME Globex: all totals at 17:00 Chicago time, Sunday to Thursday. They serve the products that close for the weekend, not those that trade around the clock, such as the
        /// cryptocurrency futures.
        /// </summary>
        public static TotalsResets CmeGlobex { get; } = CreateWithSamePriceAndVolumeResets(Chicago, new DailyReset(new TimeOnly(17, 0), DayOfWeek.Sunday, DayOfWeek.Thursday));

        /// <summary>
        /// Gets the resets of US stocks, Monday to Friday, New York time: the open, high and low at 04:00 for the pre-market and again at 09:30 for the regular session, and the volume at 04:00.
        /// Trades after the close count on until the next reset.
        /// </summary>
        public static TotalsResets UsEquities { get; } = new TotalsResets(NewYork, new[] { OnWeekdays(4, 0), OnWeekdays(9, 30) }, new[] { OnWeekdays(4, 0) });

        /// <summary>
        /// Gets the resets of US stocks with their overnight session: as <see cref="UsEquities"/>, with all totals also reset at 21:00 New York time the evening before, and the volume only then.
        /// </summary>
        public static TotalsResets UsEquitiesOvernight { get; } =
            new TotalsResets(NewYork, new[] { OnEveningsBeforeWeekdays(21, 0), OnWeekdays(4, 0), OnWeekdays(9, 30) }, new[] { OnEveningsBeforeWeekdays(21, 0) });

        /// <summary>
        /// Gets the resets of US equity and index options, New York time: the open, high and low at 20:15 the evening before, when index options start to trade, and at 09:30, and the volume at 20:15.
        /// </summary>
        public static TotalsResets UsOptions { get; } = new TotalsResets(NewYork, new[] { OnEveningsBeforeWeekdays(20, 15), OnWeekdays(9, 30) }, new[] { OnEveningsBeforeWeekdays(20, 15) });

        /// <summary>
        /// Gets the resets of US indices: at 00:00 and 09:30 New York time, Monday to Friday, so values from before the open count in the new day.
        /// </summary>
        public static TotalsResets UsIndices { get; } = CreateWithSamePriceAndVolumeResets(NewYork, OnWeekdays(0, 0), OnWeekdays(9, 30));

        /// <summary>
        /// Gets the resets of a day in UTC, as Databento's own daily bars have it: all totals at 00:00 every day.
        /// </summary>
        public static TotalsResets UtcMidnight { get; } = CreateWithSamePriceAndVolumeResets("UTC", new DailyReset(TimeOnly.MinValue));

        /// <inheritdoc/>
        public TimeZoneInfo TimeZone { get; }

        /// <inheritdoc/>
        public IReadOnlyList<TimeOnly> GetPriceResets(DateOnly date)
        {
            return TimesOn(this.priceResets, date);
        }

        /// <inheritdoc/>
        public IReadOnlyList<TimeOnly> GetVolumeResets(DateOnly date)
        {
            return TimesOn(this.volumeResets, date);
        }

        /// <summary>
        /// Finds a time zone, New York and Chicago also by their Windows names: without ICU (<c>System.Globalization.UseNls</c>) .NET on Windows does not know the IANA ones.
        /// </summary>
        internal static TimeZoneInfo FindTimeZone(string timeZoneId, Func<string, TimeZoneInfo> findSystemTimeZone)
        {
            string windowsTimeZoneId = timeZoneId switch
            {
                NewYork => "Eastern Standard Time",
                Chicago => "Central Standard Time",
                _ => null
            };

            try
            {
                return findSystemTimeZone(timeZoneId);
            }
            catch(TimeZoneNotFoundException) when(windowsTimeZoneId != null)
            {
                return findSystemTimeZone(windowsTimeZoneId);
            }
        }

        /// <summary>
        /// The resets a feed of a dataset uses unless its caller gives others.
        /// </summary>
        internal static ITotalsResets DefaultFor(string dataset)
        {
            switch(dataset)
            {
                case Datasets.GlbxMdp3:
                    return CmeGlobex;

                case Datasets.OpraPillar:
                    return UsOptions;

                case Datasets.DbixCore:
                    return UsIndices;

                case Datasets.OceaMemoir:
                    return UsEquitiesOvernight;

                case Datasets.XnasItch:
                case Datasets.XbosItch:
                case Datasets.XpsxItch:
                case Datasets.BatsPitch:
                case Datasets.BatyPitch:
                case Datasets.EdgxPitch:
                case Datasets.EdgaPitch:
                case Datasets.XnasBasic:
                case Datasets.XnysPillar:
                case Datasets.ArcxPillar:
                case Datasets.XasePillar:
                case Datasets.XchiPillar:
                case Datasets.XcisTradesBbo:
                case Datasets.XnysTrades:
                case Datasets.IexgTops:
                case Datasets.MemxMemoir:
                case Datasets.EprlDom:
                case Datasets.DbeqBasic:
                case Datasets.DbeqPlus:
                case Datasets.DbeqMax:
                case Datasets.EqusMini:
                case Datasets.EqusSummary:
                    return UsEquities;

                default:
                    return UtcMidnight;
            }
        }

        private static TotalsResets CreateWithSamePriceAndVolumeResets(string timeZoneId, params DailyReset[] resets)
        {
            return new TotalsResets(timeZoneId, resets, resets);
        }

        private static DailyReset OnWeekdays(int hour, int minute)
        {
            return new DailyReset(new TimeOnly(hour, minute), DayOfWeek.Monday, DayOfWeek.Friday);
        }

        private static DailyReset OnEveningsBeforeWeekdays(int hour, int minute)
        {
            return new DailyReset(new TimeOnly(hour, minute), DayOfWeek.Sunday, DayOfWeek.Thursday);
        }

        private static DailyReset[] CopyOf(IReadOnlyList<DailyReset> resets, string paramName)
        {
            ArgumentNullException.ThrowIfNull(resets, paramName);
            if(resets.Count == 0)
            {
                throw new ArgumentException("At least one reset is needed.", paramName);
            }

            foreach(DailyReset reset in resets)
            {
                ArgumentNullException.ThrowIfNull(reset, paramName);
            }

            return resets.ToArray();
        }

        private static TimeOnly[] TimesOn(DailyReset[] resets, DateOnly date)
        {
            return resets.Where(reset => reset.IsOn(date.DayOfWeek)).Select(reset => reset.Time).ToArray();
        }
    }
}
