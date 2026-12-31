// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Controls;
using VeyloraRx.Settings;

namespace VeyloraRx;

/// <summary>Projects local preferences, Windows handoffs and the recent performance history.</summary>
internal sealed partial class ShellModel
{
    /// <summary>Identifies commands that require restoring native controls before sending input.</summary>
    internal const string NativeVerb = "native";

    /// <summary>Identifies choices made after a settings conflict.</summary>
    internal const string ConflictVerb = "conflict";

    /// <summary>Defines the maximum number of bars in a history plot.</summary>
    private const int ChartCapacity = 30;

    /// <summary>Keeps cancellation as the default choice after a conflict.</summary>
    private static readonly Tile[] ConflictChoices =
    [
        new("Settings changed on disk    ·    Cancel my change", ConflictVerb, "cancel"),
        new("Discard my change and reload settings from disk", "reload", string.Empty),
        new("Confirm overwrite    ·    Replace disk settings with my change", ConflictVerb, "replace"),
    ];

    /// <summary>Holds the CPU chart while the page is open.</summary>
    private readonly char[] _cpuChart = new char[ChartCapacity];

    /// <summary>Holds the memory chart while the page is open.</summary>
    private readonly char[] _memoryChart = new char[ChartCapacity];

    /// <summary>Stores a local change while the user decides how to handle an external edit.</summary>
    private UserSettings? _pendingSettings;

    /// <summary>Applies a local choice without treating an ordinary retry as consent to overwrite.</summary>
    /// <param name="choice">The selected conflict resolution.</param>
    internal void ResolveConflict(string choice)
    {
        if (choice == "replace" && _pendingSettings is { } pending)
        {
            _store.Save(pending, true);
            ApplySettings(_store.Current);
        }

        _pendingSettings = null;
    }

    /// <summary>Publishes only committed settings and clears newly disabled history.</summary>
    /// <param name="settings">The validated preferences.</param>
    private void ApplySettings(UserSettings settings)
    {
        Settings = settings;
        if (!settings.ClipboardHistory)
        {
            History.Clear();
        }
    }

    /// <summary>Routes Windows shortcuts through the native taskbar reveal path.</summary>
    /// <param name="item">The registered Windows operation.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void AddControl(SystemControl item) =>
        Rows.Add(new(item.Title, SystemControls.RequiresNativeDesktop(item) ? NativeVerb : ControlAction, item.Id));

    /// <summary>Formats history only when the performance view is visible.</summary>
    /// <param name="query">The filter applied to displayed readings.</param>
    private void Performance(string query)
    {
        const string ManagerId = "task-manager";
        Add(new("Open Task Manager", ControlAction, ManagerId), query);
        if (Samples.Newest is not { } sample)
        {
            return;
        }

        var cpu = Samples.WriteCpuSparkline(_cpuChart);
        Add(new($"CPU    {sample.CpuPercent}%    ·    {Samples.AverageCpuPercent:F0}% average", ControlAction, ManagerId) { Chart = _cpuChart.AsMemory(0, cpu) }, query);
        var memory = Samples.WriteMemorySparkline(_memoryChart);
        Add(new($"Memory    {sample.MemoryPercent}%    ·    {Samples.AverageMemoryPercent:F0}% average", ControlAction, ManagerId) { Chart = _memoryChart.AsMemory(0, memory) }, query);
        var battery = sample.BatteryPercent < 0 ? "No reading" : $"{sample.BatteryPercent}%";
        var power = sample.OnAcPower ? "Connected" : "Disconnected";
        Add(new($"Battery    {battery}    ·    AC power    {power}", ControlAction, "powersleep"), query);
    }
}
