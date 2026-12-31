// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>Reuses a fixed scratch buffer while projecting one display at a time.</summary>
[System.Diagnostics.DebuggerDisplay("Visible = {_count}, Overflow = {Overflow}")]
internal sealed class DockProjection
{
    /// <summary>Limits grouping work to visible dock slots.</summary>
    private readonly DockEntry[] _entries = new DockEntry[DisplayStrip.Capacity];

    /// <summary>Resolved shortcuts indexed once per projection, outside the window loop.</summary>
    private readonly string?[] _targets = new string?[DisplayStrip.Capacity];

    /// <summary>Tracks the current display's usable width.</summary>
    private int _capacity;

    /// <summary>Tracks visible buttons.</summary>
    private int _count;

    /// <summary>Gets the number of additional running windows reachable from the picker.</summary>
    internal int Overflow { get; private set; }

    /// <summary>Gets a visible button or an empty entry.</summary>
    /// <param name="slot">The dock slot.</param>
    /// <returns>The current slot contents.</returns>
    internal DockEntry this[int slot] => _entries[slot];

    /// <summary>Resets the projection and assigns persistent launch positions first.</summary>
    /// <param name="capacity">The available display slots.</param>
    /// <param name="pins">Pinned targets in persisted order.</param>
    /// <param name="icons">Background metadata cache, when available.</param>
    internal void Start(int capacity, ReadOnlySpan<string> pins, ApplicationIcons? icons = null)
    {
        Array.Clear(_entries);
        Array.Clear(_targets);
        _capacity = capacity;
        _count = Math.Min(capacity, pins.Length);
        Overflow = 0;
        for (var i = 0; i < _count; i++)
        {
            var pin = pins[i];
            _entries[i] = new(pin, null, 0);
            if (icons is null || !pin.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var resolved = icons.Executable(pin);
            _targets[i] = string.IsNullOrEmpty(resolved) ? null : resolved;
        }
    }

    /// <summary>Combines stable application identities and exact executable pins.</summary>
    /// <param name="item">An eligible local task.</param>
    internal void Add(WindowItem item)
    {
        for (var i = 0; i < _count; i++)
        {
            ref var slot = ref _entries[i];
            if (!Matches(slot, item, _targets[i]))
            {
                continue;
            }

            slot = new(slot.Pin, item.IsActive ? item : slot.Task ?? item, slot.Count + 1);
            return;
        }

        if (_count == _capacity)
        {
            Overflow++;
            return;
        }

        _entries[_count] = new(null, item, 1);
        _count++;
    }

    /// <summary>Leaves anonymous windows separate unless their application or process lifetime is known.</summary>
    /// <param name="slot">The candidate group.</param>
    /// <param name="item">The incoming window.</param>
    /// <param name="executable">A validated shortcut identity.</param>
    /// <returns>Whether the window belongs to this position.</returns>
    private static bool Matches(DockEntry slot, WindowItem item, string? executable) =>
        slot.Task is not { } owner
            ? string.Equals(executable ?? slot.Pin, item.ExecutablePath, StringComparison.OrdinalIgnoreCase)
                || (PackageCatalog.IsTarget(slot.Pin!) && slot.Pin.AsSpan(PackageCatalog.Prefix.Length).Equals(item.ApplicationId, StringComparison.OrdinalIgnoreCase))
            : (owner.ApplicationId.Length > 0 || owner.ExecutablePath.Length > 0 || owner.ProcessStartTime != 0)
              && WindowCatalog.SameApplication(owner, item);
}
