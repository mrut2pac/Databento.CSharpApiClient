using System;
using System.Collections.Generic;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// One kind of a caller's resets, the prices' or the volume's, as moments in UTC: which was the last at a time, and which comes next.
    /// </summary>
    internal sealed class ResetSchedule
    {
        /// <summary>
        /// How many dates are searched for a reset, back and ahead. A weekend with holidays has fewer without one, and the gateway keeps bars no longer.
        /// </summary>
        internal const int SearchedDays = 7;

        private readonly TimeZoneInfo timeZone;
        private readonly Func<DateOnly, IReadOnlyList<TimeOnly>> getResets;

        /// <summary>
        /// Makes the schedule of one kind of totals, from the reset times of each date in the time zone.
        /// </summary>
        public ResetSchedule(TimeZoneInfo timeZone, Func<DateOnly, IReadOnlyList<TimeOnly>> getResets)
        {
            this.timeZone = timeZone;
            this.getResets = getResets;
        }

        /// <summary>
        /// The last reset at or before a time in UTC, or <see langword="null"/> if there is none in the days before it.
        /// </summary>
        public DateTime? LastAt(DateTime utcTime)
        {
            DateOnly localDate = this.LocalDateOf(utcTime);
            for(int daysBack = 0; daysBack <= SearchedDays; ++daysBack)
            {
                DateTime? lastReset = null;
                foreach(DateTime reset in this.ResetsOn(localDate.AddDays(-daysBack)))
                {
                    if(reset <= utcTime && !(reset <= lastReset))
                    {
                        lastReset = reset;
                    }
                }

                if(lastReset.HasValue)
                {
                    return lastReset;
                }
            }

            return null;
        }

        /// <summary>
        /// The first reset after a time in UTC, or <see langword="null"/> if there is none in the days after it.
        /// </summary>
        public DateTime? NextAfter(DateTime utcTime)
        {
            DateOnly localDate = this.LocalDateOf(utcTime);
            for(int daysAhead = 0; daysAhead <= SearchedDays; ++daysAhead)
            {
                DateTime? nextReset = null;
                foreach(DateTime reset in this.ResetsOn(localDate.AddDays(daysAhead)))
                {
                    if(reset > utcTime && !(reset >= nextReset))
                    {
                        nextReset = reset;
                    }
                }

                if(nextReset.HasValue)
                {
                    return nextReset;
                }
            }

            return null;
        }

        private DateOnly LocalDateOf(DateTime utcTime)
        {
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcTime, this.timeZone));
        }

        private IEnumerable<DateTime> ResetsOn(DateOnly date)
        {
            IReadOnlyList<TimeOnly> times = this.getResets(date)
                ?? throw new InvalidOperationException("The totals' resets gave null for " + date.ToString("O") + "; a day without a reset has an empty list.");
            foreach(TimeOnly time in times)
            {
                if(time.Ticks % TimeSpan.TicksPerSecond != 0)
                {
                    throw new InvalidOperationException("The totals' resets gave " + time.ToString("O") + " for " + date.ToString("O") + ", which is not a whole second.");
                }

                yield return this.ToUtc(date.ToDateTime(time));
            }
        }

        /// <summary>
        /// A local time in UTC: the first time after the gap for one the clocks skip, and the first of the two for one that comes twice.
        /// </summary>
        private DateTime ToUtc(DateTime localTime)
        {
            if(this.timeZone.IsInvalidTime(localTime))
            {
                // a gap starts and ends at a whole minute
                DateTime afterGap = localTime.AddTicks(-(localTime.Ticks % TimeSpan.TicksPerMinute));
                while(this.timeZone.IsInvalidTime(afterGap))
                {
                    afterGap = afterGap.AddMinutes(1);
                }

                return TimeZoneInfo.ConvertTimeToUtc(afterGap, this.timeZone);
            }

            if(this.timeZone.IsAmbiguousTime(localTime))
            {
                TimeSpan[] offsets = this.timeZone.GetAmbiguousTimeOffsets(localTime);
                TimeSpan firstOffset = offsets[0] > offsets[1] ? offsets[0] : offsets[1];
                return DateTime.SpecifyKind(localTime - firstOffset, DateTimeKind.Utc);
            }

            return TimeZoneInfo.ConvertTimeToUtc(localTime, this.timeZone);
        }
    }
}
