// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace VeyloraRx.Plans;

/// <summary>Stores personal tasks, appointments and countdowns. Call from one UI thread.</summary>
[System.Diagnostics.DebuggerDisplay("PlanBook: {Rows}")]
public sealed class PlanBook
{
    /// <summary>The number of timer command tokens.</summary>
    private const int TimerParts = 3;

    /// <summary>The longest permitted countdown.</summary>
    private const int MaximumMinutes = 525_600;

    /// <summary>The relative date marker.</summary>
    private const string TomorrowMarker = " tomorrow ";

    /// <summary>The explicit date suffix size.</summary>
    private const int DateSuffixLength = 16;

    /// <summary>The storagePath.</summary>
    private readonly string _storagePath;

    /// <summary>The timeProvider.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>The entries.</summary>
    private readonly List<PlanEntry> _entries;

    /// <summary>The last immutable row snapshot.</summary>
    private IReadOnlyList<PlanRow> _rows = [];

    /// <summary>Whether mutations require a fresh snapshot.</summary>
    private bool _rowsDirty = true;

    /// <summary>Earliest active deadline in UTC ticks, or a sentinel beyond the calendar.</summary>
    private long _nextDeadline = long.MaxValue;

    /// <summary>The clock instant used for the snapshot.</summary>
    private DateTimeOffset _snapshotTime;

    /// <summary>Initializes a new instance of the <see cref="PlanBook"/> class.</summary>
    /// <param name="storagePath">A JSON file path.</param>
    public PlanBook(string storagePath)
        : this(storagePath, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PlanBook"/> class.</summary>
    /// <param name="storagePath">A JSON file path.</param>
    /// <param name="timeProvider">An optional clock.</param>
    public PlanBook(string storagePath, TimeProvider? timeProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storagePath);
        _storagePath = Path.GetFullPath(storagePath);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _entries = [];
        if (!File.Exists(_storagePath))
        {
            return;
        }

        try
        {
            _entries = PlanStorage.Read(_storagePath);
            UpdateDeadline();
        }
        catch (JsonException)
        {
            RecoveryFilePath = PreserveDamagedStorage();
        }
        catch (InvalidOperationException)
        {
            RecoveryFilePath = PreserveDamagedStorage();
        }
        catch (FormatException)
        {
            RecoveryFilePath = PreserveDamagedStorage();
        }
        catch (OverflowException)
        {
            RecoveryFilePath = PreserveDamagedStorage();
        }
    }

    /// <summary>Gets immutable display rows in creation order.</summary>
    public IReadOnlyList<PlanRow> Rows
    {
        get
        {
            var now = _nextDeadline == long.MaxValue ? default : _timeProvider.GetUtcNow();
            if (!_rowsDirty && _snapshotTime == now)
            {
                return _rows;
            }

            RefreshRows(now);
            return _rows;
        }
    }

    /// <summary>Gets the preserved damaged JSON path when startup recovered an empty book.</summary>
    public string? RecoveryFilePath { get; }

    /// <summary>Gets the local clock instant.</summary>
    private DateTimeOffset Now => _timeProvider.GetLocalNow();

    /// <summary>
    /// Executes + title, + title tomorrow HH:mm, + title yyyy-MM-dd HH:mm or timer minutes title.
    /// Dates accept all-day instead of HH:mm. Append daily, weekly or monthly to repeat a task or appointment.
    /// </summary>
    /// <param name="command">The command text.</param>
    /// <returns>Whether a valid item was created.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Execute(string command) => Execute(command, null);

    /// <summary>Accepts a parsed plan only when it matches the requested command type.</summary>
    /// <param name="command">Plan command in the same format as the interactive editor.</param>
    /// <param name="expectedKind">Required item type, or null for automatic detection.</param>
    /// <returns>Whether the requested item was saved.</returns>
    public bool Execute(string command, PlanKind? expectedKind)
    {
        ArgumentNullException.ThrowIfNull(command);
        var text = command.Trim();
        if (text.StartsWith("timer ", StringComparison.OrdinalIgnoreCase))
        {
            if (!AddTimer(text))
            {
                return false;
            }
        }
        else if (text.StartsWith('+'))
        {
            if (!AddPlan(text[1..].Trim()))
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        if (expectedKind.HasValue && _entries[^1].Kind != expectedKind.Value)
        {
            _entries.RemoveAt(_entries.Count - 1);
            return false;
        }

        try
        {
            Save();
        }
        catch
        {
            _entries.RemoveAt(_entries.Count - 1);
            throw;
        }

        return true;
    }

    /// <summary>Marks expired running timers complete and persists changes.</summary>
    public void Tick()
    {
        if (_nextDeadline == long.MaxValue)
        {
            return;
        }

        var now = _timeProvider.GetUtcNow().UtcTicks;
        if (now < _nextDeadline)
        {
            return;
        }

        var changed = new List<PlanEntry>();
        foreach (var entry in _entries)
        {
            if (Deadline(entry) > now)
            {
                continue;
            }

            entry.IsCompleted = true;
            changed.Add(entry);
        }

        try
        {
            Save();
        }
        catch
        {
            foreach (var entry in changed)
            {
                entry.IsCompleted = false;
            }

            throw;
        }
    }

    /// <summary>Completes an item.</summary>
    /// <param name="id">The item identity.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Complete(Guid id) => Change(id, entry =>
    {
        entry.IsCompleted = !AdvanceOccurrence(entry);
        entry.IsPaused = false;
    });

    /// <summary>Deletes an item.</summary>
    /// <param name="id">The item identity.</param>
    public void Delete(Guid id)
    {
        List<(int Index, PlanEntry Entry)>? removed = null;
        for (var index = _entries.Count - 1; index >= 0; index--)
        {
            if (_entries[index].Id != id)
            {
                continue;
            }

            (removed ??= []).Add((index, _entries[index]));
            _entries.RemoveAt(index);
        }

        try
        {
            Save();
        }
        catch
        {
            if (removed is not null)
            {
                for (var index = removed.Count - 1; index >= 0; index--)
                {
                    var item = removed[index];
                    _entries.Insert(item.Index, item.Entry);
                }
            }

            throw;
        }
    }

    /// <summary>Pauses a running countdown.</summary>
    /// <param name="id">The item identity.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Pause(Guid id) => Change(id, entry =>
    {
        if (entry.Kind == PlanKind.Timer && !entry.IsCompleted && !entry.IsPaused)
        {
            entry.PausedRemaining = Remaining(entry, _timeProvider.GetUtcNow());
            entry.IsPaused = true;
        }
    });

    /// <summary>Resumes a paused countdown.</summary>
    /// <param name="id">The item identity.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Resume(Guid id) => Change(id, entry =>
    {
        if (entry.Kind == PlanKind.Timer && entry.IsPaused && !entry.IsCompleted)
        {
            entry.DueAt = Now + entry.PausedRemaining;
            entry.IsPaused = false;
        }
    });

    /// <summary>Restarts a timer with its original duration.</summary>
    /// <param name="id">The item identity.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Restart(Guid id) => Change(id, entry =>
    {
        if (entry.Kind == PlanKind.Timer)
        {
            entry.IsCompleted = false;
            entry.IsPaused = false;
            entry.DueAt = Now + entry.Duration;
        }
    });

    /// <summary>Gets the absolute timer deadline.</summary>
    /// <param name="entry">The saved item.</param>
    /// <returns>UTC ticks or the inactive sentinel.</returns>
    private static long Deadline(PlanEntry entry) =>
        entry.Kind == PlanKind.Timer && !entry.IsCompleted && !entry.IsPaused
            ? entry.DueAt.GetValueOrDefault().UtcTicks
            : long.MaxValue;

    /// <summary>Calculates remaining time.</summary>
    /// <param name="entry">The item.</param>
    /// <param name="now">The instant shared by the snapshot.</param>
    /// <returns>The nonnegative remaining duration.</returns>
    private static TimeSpan Remaining(PlanEntry entry, DateTimeOffset now)
    {
        if (entry.Kind != PlanKind.Timer || entry.IsCompleted)
        {
            return TimeSpan.Zero;
        }

        var remaining = entry.IsPaused ? entry.PausedRemaining : entry.DueAt.GetValueOrDefault() - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>Removes a named repeat suffix from a command.</summary>
    /// <param name="title">The command text.</param>
    /// <returns>The repeat interval.</returns>
    private static PlanRecurrence ReadRecurrence(ref string title)
    {
        var lastSpace = title.LastIndexOf(' ');
        if (lastSpace <= 0 || !Enum.TryParse<PlanRecurrence>(title[(lastSpace + 1)..], true, out var parsed) || !Enum.IsDefined(parsed) || parsed == PlanRecurrence.None
            || !title[(lastSpace + 1)..].Equals(parsed.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return PlanRecurrence.None;
        }

        title = title[..lastSpace].TrimEnd();
        return parsed;
    }

    /// <summary>Skips missing wall times and selects the later instant in an overlap.</summary>
    /// <param name="date">An unspecified wall time.</param>
    /// <param name="zone">The schedule zone.</param>
    /// <returns>The resolved instant or null for a gap.</returns>
    private static DateTimeOffset? Resolve(DateTime date, TimeZoneInfo zone)
    {
        if (zone.IsInvalidTime(date))
        {
            return null;
        }

        var offset = zone.IsAmbiguousTime(date) ? zone.GetAmbiguousTimeOffsets(date).Min() : zone.GetUtcOffset(date);
        var utcTicks = date.Ticks - offset.Ticks;
        return utcTicks < 0 || utcTicks > DateTime.MaxValue.Ticks ? null : new DateTimeOffset(date, offset);
    }

    /// <summary>Jumps directly to the candidate period, retaining month-end intent.</summary>
    /// <param name="entry">The repeating item.</param>
    /// <param name="due">The preceding occurrence.</param>
    /// <param name="today">Today's date in the schedule zone.</param>
    /// <returns>The candidate wall time.</returns>
    private static DateTime NextDate(PlanEntry entry, DateTime due, DateTime today)
    {
        const int DaysPerWeek = 7;
        const int MonthsPerYear = 12;
        if (entry.Recurrence == PlanRecurrence.Monthly)
        {
            var months = Math.Max(1, ((today.Year - due.Year) * MonthsPerYear) + today.Month - due.Month);
            var next = due.AddDays(1 - due.Day).AddMonths(months);
            var day = entry.RecurrenceDay == 0 ? due.Day : entry.RecurrenceDay;
            entry.RecurrenceDay = day;
            return next.AddDays(Math.Min(day, DateTime.DaysInMonth(next.Year, next.Month)) - 1);
        }

        var days = entry.Recurrence == PlanRecurrence.Weekly ? DaysPerWeek : 1;
        var intervals = Math.Max(1, (DateOnly.FromDateTime(today).DayNumber - DateOnly.FromDateTime(due).DayNumber) / days);
        return due.AddDays(intervals * days);
    }

    /// <summary>Parses a task or calendar appointment.</summary>
    /// <param name="title">The command following the plus prefix.</param>
    /// <returns>Whether an item was created.</returns>
    private bool AddPlan(string title)
    {
        if (title.Length == 0)
        {
            return false;
        }

        const string ZoneMarker = " tz:";
        var zoneIndex = title.LastIndexOf(ZoneMarker, StringComparison.OrdinalIgnoreCase);
        var zone = _timeProvider.LocalTimeZone;
        string? zoneId = null;
        if (zoneIndex >= 0)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(title[(zoneIndex + ZoneMarker.Length)..].Trim(), out zone))
            {
                return false;
            }

            zoneId = zone.Id;
            title = title[..zoneIndex].TrimEnd();
        }

        return AddScheduledPlan(title, zone, zoneId);
    }

    /// <summary>Creates an item after validating the wall time.</summary>
    /// <param name="title">The command without the zone suffix.</param>
    /// <param name="zone">The calendar zone.</param>
    /// <param name="zoneId">The selected zone identifier or null for local time.</param>
    /// <returns>Whether the item was created.</returns>
    private bool AddScheduledPlan(string title, TimeZoneInfo zone, string? zoneId)
    {
        var recurrence = ReadRecurrence(ref title);
        const string AllDaySuffix = " all-day";
        var allDay = title.EndsWith(AllDaySuffix, StringComparison.OrdinalIgnoreCase);
        if (allDay)
        {
            title = $"{title[..^AllDaySuffix.Length]} 00:00";
        }

        var date = ReadSchedule(ref title, zone);
        if ((allDay || zoneId is not null) && !date.HasValue)
        {
            return false;
        }

        DateTimeOffset? due = null;
        if (date.HasValue && (due = Resolve(date.Value, zone)) is null)
        {
            return false;
        }

        var kind = due.HasValue ? PlanKind.Appointment : PlanKind.Todo;
        if (recurrence != PlanRecurrence.None && !due.HasValue)
        {
            due = Now;
        }

        _entries.Add(new PlanEntry { Title = title, Kind = kind, ZoneId = zoneId, DueAt = due, IsAllDay = allDay, Recurrence = recurrence, RecurrenceDay = due.GetValueOrDefault().Day });
        return true;
    }

    /// <summary>Removes a recognized date suffix from a command.</summary>
    /// <param name="title">The command text.</param>
    /// <param name="zone">The calendar used for relative dates.</param>
    /// <returns>The scheduled wall time, if recognized.</returns>
    private DateTime? ReadSchedule(ref string title, TimeZoneInfo zone)
    {
        var tomorrow = title.LastIndexOf(TomorrowMarker, StringComparison.OrdinalIgnoreCase);
        if (tomorrow > 0 && TimeOnly.TryParseExact(title[(tomorrow + TomorrowMarker.Length)..], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            var localDate = TimeZoneInfo.ConvertTime(Now, zone).Date.AddDays(1).Add(time.ToTimeSpan());
            title = title[..tomorrow];
            return localDate;
        }

        if (title.Length <= DateSuffixLength + 1 || title[^(DateSuffixLength + 1)] != ' '
            || !DateTime.TryParseExact(title[^DateSuffixLength..], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return null;
        }

        title = title[..^(DateSuffixLength + 1)];
        return date;
    }

    /// <summary>Creates one immutable display snapshot.</summary>
    /// <param name="now">The snapshot clock instant.</param>
    private void RefreshRows(DateTimeOffset now)
    {
        var rows = new PlanRow[_entries.Count];
        for (var index = 0; index < _entries.Count; index++)
        {
            var entry = _entries[index];
            rows[index] = new(entry.Id, entry.Title, entry.Kind, entry.IsCompleted, entry.IsPaused, entry.DueAt, Remaining(entry, now))
            {
                ZoneId = entry.ZoneId,
                Recurrence = entry.Recurrence,
                IsAllDay = entry.IsAllDay,
            };
        }

        _rows = Array.AsReadOnly(rows);
        _snapshotTime = now;
        _rowsDirty = false;
    }

    /// <summary>Parses a countdown command.</summary>
    /// <param name="text">The command.</param>
    /// <returns>Whether a timer was created.</returns>
    private bool AddTimer(string text)
    {
        var parts = text.Split(' ', TimerParts, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != TimerParts || !double.TryParse(parts[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var minutes)
            || !double.IsFinite(minutes) || minutes <= 0 || minutes > MaximumMinutes)
        {
            return false;
        }

        var duration = TimeSpan.FromMinutes(minutes);
        if (duration == TimeSpan.Zero)
        {
            return false;
        }

        _entries.Add(new PlanEntry { Title = parts[2], Kind = PlanKind.Timer, Duration = duration, PausedRemaining = duration, DueAt = Now + duration });
        return true;
    }

    /// <summary>Finds the next wake time only after loading or committing a change.</summary>
    private void UpdateDeadline()
    {
        _nextDeadline = long.MaxValue;
        foreach (var entry in _entries)
        {
            _nextDeadline = Math.Min(_nextDeadline, Deadline(entry));
        }
    }

    /// <summary>Applies and persists a mutation.</summary>
    /// <param name="id">The identity.</param>
    /// <param name="action">The mutation.</param>
    private void Change(Guid id, Action<PlanEntry> action)
    {
        var entry = _entries.Find(entry => entry.Id == id);
        if (entry is null)
        {
            return;
        }

        var completed = entry.IsCompleted;
        var paused = entry.IsPaused;
        var dueAt = entry.DueAt;
        var pausedRemaining = entry.PausedRemaining;
        var recurrenceDay = entry.RecurrenceDay;
        try
        {
            action(entry);
            Save();
        }
        catch
        {
            entry.IsCompleted = completed;
            entry.IsPaused = paused;
            entry.DueAt = dueAt;
            entry.PausedRemaining = pausedRemaining;
            entry.RecurrenceDay = recurrenceDay;
            throw;
        }
    }

    /// <summary>Advances a repeating item to the first occurrence after the current clock.</summary>
    /// <param name="entry">The completed occurrence.</param>
    /// <returns>Whether a future occurrence was scheduled.</returns>
    private bool AdvanceOccurrence(PlanEntry entry)
    {
        if (entry.Recurrence == PlanRecurrence.None || !entry.DueAt.HasValue)
        {
            return false;
        }

        var zone = _timeProvider.LocalTimeZone;
        if (entry.ZoneId is not null && !TimeZoneInfo.TryFindSystemTimeZoneById(entry.ZoneId, out zone))
        {
            // Keep the series pending until Windows can resolve the saved zone again.
            return true;
        }

        var now = Now;
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var due = entry.DueAt.Value.DateTime;
        try
        {
            do
            {
                due = NextDate(entry, due, today);
                var candidate = Resolve(due, zone);
                if (candidate > now)
                {
                    entry.DueAt = candidate;
                    return true;
                }
            }
            while (true);
        }
        catch (ArgumentOutOfRangeException)
        {
            // The last occurrence has reached the end of the supported calendar.
            return false;
        }
    }

    /// <summary>Atomically replaces stored data.</summary>
    private void Save()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(_storagePath)!);
        var temporary = $"{_storagePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            PlanStorage.Write(temporary, _entries);
            File.Move(temporary, _storagePath, true);
            UpdateDeadline();
            _rowsDirty = true;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Preserves the damaged bytes before a future save can replace them.</summary>
    /// <returns>The unique recovery path.</returns>
    private string PreserveDamagedStorage()
    {
        var recoveryPath = $"{_storagePath}.{Guid.NewGuid():N}.corrupt";
        File.Move(_storagePath, recoveryPath);
        return recoveryPath;
    }
}
