// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using VeyloraRx.Plans;

namespace VeyloraRx;

/// <summary>Projects the date navigator and zone choices into the native launcher list.</summary>
internal sealed partial class ShellModel
{
    /// <summary>Changes the current input without committing a plan.</summary>
    internal const string EditPlanVerb = "edit-plan";

    /// <summary>Selects an installed time zone for the active draft.</summary>
    internal const string ZoneVerb = "plan-zone";

    /// <summary>Separates the time zone from the rest of the draft.</summary>
    private const string ZoneMarker = " tz:";

    /// <summary>Unambiguous calendar navigation input.</summary>
    private const string DayFormat = "yyyy-MM-dd";

    /// <summary>Delays system enumeration until the user first requests the picker.</summary>
    private static readonly Lazy<Tile[]> ZoneRows = new(BuildZoneRows);

    /// <summary>Builds the next edit value, materializing only the selected zone's full command.</summary>
    /// <param name="query">The current edit contents.</param>
    /// <param name="row">The selected choice.</param>
    /// <returns>The replacement input.</returns>
    internal static string PlanInput(string query, in Tile row) => row.Verb == ZoneVerb
        ? string.Concat(query.AsSpan(0, query.LastIndexOf(ZoneMarker, StringComparison.OrdinalIgnoreCase)).Trim(), ZoneMarker, row.Target)
        : row.Target;

    /// <summary>Builds reusable labels without retaining any personal appointment text.</summary>
    /// <returns>Installed zones in Windows display order.</returns>
    private static Tile[] BuildZoneRows()
    {
        var zones = TimeZoneInfo.GetSystemTimeZones();
        var rows = new Tile[zones.Count];
        for (var index = 0; index < rows.Length; index++)
        {
            var zone = zones[index];
            rows[index] = new($"{zone.Id}    {zone.DisplayName}", ZoneVerb, zone.Id);
        }

        return rows;
    }

    /// <summary>Shows a save action only for a complete zone selection or local draft.</summary>
    /// <param name="query">The appointment command.</param>
    private void AddDraft(string query)
    {
        var marker = query.LastIndexOf(ZoneMarker, StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            Rows.Add(new($"Add    {query}", "plan", query));
            if (query.Length + ZoneMarker.Length <= Desktop.InputLength)
            {
                Rows.Add(new("Choose time zone    ·    Type a city or zone name", EditPlanVerb, query + ZoneMarker));
            }

            return;
        }

        var term = query.AsSpan(marker + ZoneMarker.Length).Trim();
        foreach (ref readonly var row in ZoneRows.Value.AsSpan())
        {
            if (marker + ZoneMarker.Length + row.Target.Length > Desktop.InputLength)
            {
                continue;
            }

            if (row.Target.AsSpan().Equals(term, StringComparison.OrdinalIgnoreCase))
            {
                Rows.Insert(0, new($"Add    {query}", "plan", query));
            }
            else if (row.Title.AsSpan().Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                Rows.Add(row);
            }
        }

        Rows.Add(new("Use local time    ·    Remove time zone", EditPlanVerb, query[..marker]));
    }

    /// <summary>Projects an explicit day, or leaves the ordinary text filter active.</summary>
    /// <param name="query">Date or filter.</param>
    /// <returns>Whether the day agenda replaces the unfiltered list.</returns>
    private bool AddCalendar(string query)
    {
        var today = DateOnly.FromDateTime(TimeProvider.System.GetLocalNow().Date);
        var selected = DateOnly.TryParseExact(query, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
        Rows.Add(new(string.Create(CultureInfo.InvariantCulture, $"{(selected ? date : today):dddd, d MMMM yyyy}    ·    Windows date and time"), ControlAction, "dateandtime"));
        if (selected)
        {
            AddDay(date);
            AddNavigation(date);
        }

        if (selected || query.Length == 0)
        {
            AddDateChoice("Today", today);
        }

        return selected;
    }

    /// <summary>Lists current appointment occurrences using their displayed calendar dates.</summary>
    /// <param name="date">The chosen day.</param>
    private void AddDay(DateOnly date)
    {
        var start = Rows.Count;
        foreach (var entry in Plans.Rows)
        {
            if (entry.Kind != PlanKind.Appointment || entry.DueAt is not { } due || DateOnly.FromDateTime(due.DateTime) != date)
            {
                continue;
            }

            var status = entry.IsCompleted ? "Completed" : "Scheduled";
            Rows.Add(new($"{status}    {entry.DisplaySchedule}    {entry.Title}", "task", entry.Id.ToString("D")));
        }

        Rows.Add(new(start == Rows.Count ? "No appointments    ·    Show all plans" : "Show all plans", EditPlanVerb, string.Empty));
    }

    /// <summary>Omits destinations outside the supported calendar.</summary>
    /// <param name="date">The displayed day.</param>
    private void AddNavigation(DateOnly date)
    {
        if (date > DateOnly.MinValue)
        {
            AddDateChoice("Previous day", date.AddDays(-1));
        }

        if (date < DateOnly.MaxValue)
        {
            AddDateChoice("Next day", date.AddDays(1));
        }

        if (date > DateOnly.MinValue.AddMonths(1).AddDays(-1))
        {
            AddDateChoice("Previous month", date.AddMonths(-1));
        }

        if (date < DateOnly.MaxValue.AddMonths(-1).AddDays(1))
        {
            AddDateChoice("Next month", date.AddMonths(1));
        }
    }

    /// <summary>Shows the destination date in the accessible list text.</summary>
    /// <param name="action">Direction or relative date.</param>
    /// <param name="date">Destination date.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddDateChoice(string action, DateOnly date) =>
        Rows.Add(new(string.Create(CultureInfo.InvariantCulture, $"{action}    {date:dddd, d MMMM yyyy}"), EditPlanVerb, date.ToString(DayFormat, CultureInfo.InvariantCulture)));
}
