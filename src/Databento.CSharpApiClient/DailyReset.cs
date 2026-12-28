using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// A time of day at which <see cref="TotalsResets"/> resets totals, on every day from one day of the week to another.
    /// </summary>
    public sealed class DailyReset
    {
        /// <summary>
        /// Initializes a reset on every day of the week.
        /// </summary>
        /// <param name="time">Time of day, a whole second.</param>
        /// <exception cref="ArgumentException"><paramref name="time"/> is not a whole second, in which a one-second bar could not be split.</exception>
        public DailyReset(TimeOnly time)
            : this(time, DayOfWeek.Sunday, DayOfWeek.Saturday)
        {
        }

        /// <summary>
        /// Initializes a reset on the days from <paramref name="firstDay"/> to <paramref name="lastDay"/>, both included, such as Sunday to Thursday.
        /// </summary>
        /// <param name="time">Time of day, a whole second.</param>
        /// <param name="firstDay">First day of the week with the reset.</param>
        /// <param name="lastDay">Last day of the week with the reset; it may come earlier in the week than <paramref name="firstDay"/>, as Friday to Monday.</param>
        /// <exception cref="ArgumentException"><paramref name="time"/> is not a whole second, in which a one-second bar could not be split.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A day is not a <see cref="DayOfWeek"/>.</exception>
        public DailyReset(TimeOnly time, DayOfWeek firstDay, DayOfWeek lastDay)
        {
            if(time.Ticks % TimeSpan.TicksPerSecond != 0)
            {
                throw new ArgumentException("A reset must be at a whole second.", nameof(time));
            }

            if(!Enum.IsDefined(firstDay) || !Enum.IsDefined(lastDay))
            {
                throw new ArgumentOutOfRangeException(Enum.IsDefined(firstDay) ? nameof(lastDay) : nameof(firstDay), "Not a day of the week.");
            }

            this.Time = time;
            this.FirstDay = firstDay;
            this.LastDay = lastDay;
        }

        /// <summary>
        /// Gets the time of day.
        /// </summary>
        public TimeOnly Time { get; }

        /// <summary>
        /// Gets the first day of the week with the reset.
        /// </summary>
        public DayOfWeek FirstDay { get; }

        /// <summary>
        /// Gets the last day of the week with the reset.
        /// </summary>
        public DayOfWeek LastDay { get; }

        /// <summary>
        /// Whether the reset is on a day of the week.
        /// </summary>
        internal bool IsOn(DayOfWeek day)
        {
            return this.FirstDay <= this.LastDay ? day >= this.FirstDay && day <= this.LastDay : day >= this.FirstDay || day <= this.LastDay;
        }
    }
}
