using System;
using System.Collections.Generic;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// When a quote's totals start again from nothing, as times of day in a time zone, the open, high and low apart from the volume. <see cref="TotalsResets"/> has ready-made ones and makes others
    /// from times and days of the week; implement this for what those cannot say, such as holidays.
    /// </summary>
    /// <remarks>
    /// A total counts from its last reset until the next one. The feed asks for the dates around the one it is at, possibly from two threads at once, and expects the same
    /// answer each time.
    /// </remarks>
    public interface ITotalsResets
    {
        /// <summary>
        /// Gets the time zone of the dates and times.
        /// </summary>
        TimeZoneInfo TimeZone { get; }

        /// <summary>
        /// Gives the times of a date at which the open, high and low are reset, in any order: whole seconds, and none on a day without a reset, such as a holiday.
        /// </summary>
        /// <param name="date">Date in <see cref="TimeZone"/>.</param>
        IReadOnlyList<TimeOnly> GetPriceResets(DateOnly date);

        /// <summary>
        /// Gives the times of a date at which the volume is reset, in any order: whole seconds, and none on a day without a reset, such as a holiday.
        /// </summary>
        /// <param name="date">Date in <see cref="TimeZone"/>.</param>
        IReadOnlyList<TimeOnly> GetVolumeResets(DateOnly date);
    }
}
