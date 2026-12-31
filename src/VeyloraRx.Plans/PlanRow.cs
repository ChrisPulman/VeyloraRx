// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Globalization;

namespace VeyloraRx.Plans;

/// <summary>An immutable snapshot suitable for display.</summary>
/// <param name="Id">The stable identity.</param>
/// <param name="Title">The item title.</param>
/// <param name="Kind">The item kind.</param>
/// <param name="IsCompleted">Whether the item is complete.</param>
/// <param name="IsPaused">Whether countdown is paused.</param>
/// <param name="DueAt">The scheduled instant.</param>
/// <param name="Remaining">The remaining countdown.</param>
[System.Diagnostics.DebuggerDisplay("PlanRow: {Countdown}")]
public sealed record PlanRow(Guid Id, string Title, PlanKind Kind, bool IsCompleted, bool IsPaused, DateTimeOffset? DueAt, TimeSpan Remaining)
{
    /// <summary>Gets the calendar repeat interval.</summary>
    public PlanRecurrence Recurrence { get; init; }

    /// <summary>Gets whether the scheduled date is an all-day appointment.</summary>
    public bool IsAllDay { get; init; }

    /// <summary>Gets the selected system zone, if specified.</summary>
    public string? ZoneId { get; init; }

    /// <summary>Gets a culture-independent schedule suitable for visible and accessible text.</summary>
    public string DisplaySchedule => string.Create(CultureInfo.InvariantCulture, $"{DueAt:yyyy-MM-dd} {ScheduleTime}{RepeatText} {ZoneId}").Trim();

    /// <summary>Gets the remaining countdown, including hours when necessary.</summary>
    public string Countdown => string.Create(CultureInfo.InvariantCulture, $"{(long)Remaining.TotalHours:00}:{Remaining.Minutes:00}:{Remaining.Seconds:00}");

    /// <summary>Gets the time component of the schedule.</summary>
    private string ScheduleTime => IsAllDay ? "all-day" : DueAt?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Gets the optional repeat description.</summary>
    private string RepeatText => Recurrence == PlanRecurrence.None ? string.Empty : $" {Recurrence}";
}
