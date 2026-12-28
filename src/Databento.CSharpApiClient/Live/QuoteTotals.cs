using System;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A contract's running totals, added up from bars or trades in the order of their time. The prices and the volume each count from their own last reset, and start again when an update's time
    /// reaches the next one. Times are in UTC.
    /// </summary>
    internal sealed class QuoteTotals
    {
        private readonly ResetWindow priceWindow;
        private readonly ResetWindow volumeWindow;

        /// <summary>
        /// Initializes empty totals that count from the last resets at a time. Each kind is complete once it has its earlier part, or from its next reset on.
        /// </summary>
        /// <param name="priceSchedule">Resets of the open, high and low</param>
        /// <param name="volumeSchedule">Resets of the volume</param>
        /// <param name="utcTime">Time whose last resets the totals count from</param>
        public QuoteTotals(ResetSchedule priceSchedule, ResetSchedule volumeSchedule, DateTime utcTime)
        {
            this.priceWindow = new ResetWindow(priceSchedule, utcTime);
            this.volumeWindow = new ResetWindow(volumeSchedule, utcTime);
        }

        /// <summary>
        /// Gets whether both the prices and the volume have everything since their reset.
        /// </summary>
        public bool IsComplete => this.priceWindow.IsComplete && this.volumeWindow.IsComplete;

        /// <summary>
        /// Gets the reset the prices count from.
        /// </summary>
        public DateTime PriceTotalsSince => this.priceWindow.LastReset;

        /// <summary>
        /// Gets the reset the volume counts from.
        /// </summary>
        public DateTime VolumeSince => this.volumeWindow.LastReset;

        /// <summary>
        /// Gets the earlier of the two resets, from which the bars are needed.
        /// </summary>
        public DateTime EarliestReset => this.PriceTotalsSince < this.VolumeSince ? this.PriceTotalsSince : this.VolumeSince;

        /// <summary>
        /// Gets the first price since the prices' reset, or <see langword="null"/> without a trade.
        /// </summary>
        public double? Open { get; private set; }

        /// <summary>
        /// Gets the highest price since the prices' reset, or <see langword="null"/> without a trade.
        /// </summary>
        public double? High { get; private set; }

        /// <summary>
        /// Gets the lowest price since the prices' reset, or <see langword="null"/> without a trade.
        /// </summary>
        public double? Low { get; private set; }

        /// <summary>
        /// Gets the volume since the volume's reset.
        /// </summary>
        public long Volume { get; private set; }

        /// <summary>
        /// Starts again whichever totals have a reset up to the time.
        /// </summary>
        public void AdvanceTo(DateTime utcTime)
        {
            if(this.priceWindow.AdvanceTo(utcTime))
            {
                this.Open = null;
                this.High = null;
                this.Low = null;
            }

            if(this.volumeWindow.AdvanceTo(utcTime))
            {
                this.Volume = 0;
            }
        }

        /// <summary>
        /// Adds a bar, or a trade as a bar of one price. What happened before a kind's last reset does not count in that kind.
        /// </summary>
        public void Add(DateTime utcTime, double open, double high, double low, long volume)
        {
            this.AdvanceTo(utcTime);
            if(utcTime >= this.priceWindow.LastReset)
            {
                this.Open ??= open;
                this.High = this.High >= high ? this.High : high;
                this.Low = this.Low <= low ? this.Low : low;
            }

            if(utcTime >= this.volumeWindow.LastReset)
            {
                this.Volume += volume;
            }
        }

        /// <summary>
        /// Adds the totals of everything before these began, which makes them complete. A kind that was reset since does not count its earlier part, which is of the day before.
        /// </summary>
        public void AddEarlier(QuoteTotals earlier)
        {
            if(earlier.PriceTotalsSince == this.PriceTotalsSince)
            {
                this.Open = earlier.Open ?? this.Open;
                this.High = this.High >= earlier.High ? this.High : earlier.High ?? this.High;
                this.Low = this.Low <= earlier.Low ? this.Low : earlier.Low ?? this.Low;
            }

            if(earlier.VolumeSince == this.VolumeSince)
            {
                this.Volume += earlier.Volume;
            }

            this.priceWindow.IsComplete = true;
            this.volumeWindow.IsComplete = true;
        }

        /// <summary>
        /// The time between a kind's last reset and its next.
        /// </summary>
        private sealed class ResetWindow
        {
            private readonly ResetSchedule schedule;
            private DateTime nextCheck;

            /// <summary>
            /// Begins at the last reset at the time, incomplete.
            /// </summary>
            public ResetWindow(ResetSchedule schedule, DateTime utcTime)
            {
                this.schedule = schedule;
                this.LastReset = schedule.LastAt(utcTime)
                    ?? throw new InvalidOperationException("The totals' resets have none in the " + ResetSchedule.SearchedDays + " days before " + utcTime.ToString("O") + ".");
                this.SetNextCheck(utcTime);
            }

            /// <summary>
            /// Gets the reset the window counts from.
            /// </summary>
            public DateTime LastReset { get; private set; }

            /// <summary>
            /// Gets or sets whether the window has everything since its reset.
            /// </summary>
            public bool IsComplete { get; set; }

            /// <summary>
            /// Moves to the last reset at the time, and says whether that is a later one.
            /// </summary>
            public bool AdvanceTo(DateTime utcTime)
            {
                if(utcTime < this.nextCheck)
                {
                    return false;
                }

                DateTime? lastReset = this.schedule.LastAt(utcTime);
                this.SetNextCheck(utcTime);
                if(!(lastReset > this.LastReset))
                {
                    return false;
                }

                this.LastReset = lastReset.Value;
                this.IsComplete = true;
                return true;
            }

            /// <summary>
            /// The next reset, or a look for one a week on if there is none until then.
            /// </summary>
            private void SetNextCheck(DateTime utcTime)
            {
                this.nextCheck = this.schedule.NextAfter(utcTime) ?? utcTime.AddDays(ResetSchedule.SearchedDays);
            }
        }
    }
}
