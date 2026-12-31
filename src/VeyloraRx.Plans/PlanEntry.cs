// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Plans;

/// <summary>The persisted item data.</summary>
internal sealed class PlanEntry
{
    /// <summary>Gets or sets the Id.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the Title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the Kind.</summary>
    public PlanKind Kind { get; set; }

    /// <summary>Gets or sets the IsCompleted.</summary>
    public bool IsCompleted { get; set; }

    /// <summary>Gets or sets the IsPaused.</summary>
    public bool IsPaused { get; set; }

    /// <summary>Gets or sets the DueAt.</summary>
    public DateTimeOffset? DueAt { get; set; }

    /// <summary>Gets or sets the selected system zone. Null follows the local clock.</summary>
    public string? ZoneId { get; set; }

    /// <summary>Gets or sets the Duration.</summary>
    public TimeSpan Duration { get; set; }

    /// <summary>Gets or sets the PausedRemaining.</summary>
    public TimeSpan PausedRemaining { get; set; }

    /// <summary>Gets or sets the recurrence interval.</summary>
    public PlanRecurrence Recurrence { get; set; }

    /// <summary>Gets or sets whether the appointment spans the calendar day.</summary>
    public bool IsAllDay { get; set; }

    /// <summary>Gets or sets the original monthly day, preserving month-end intent.</summary>
    public int RecurrenceDay { get; set; }
}
