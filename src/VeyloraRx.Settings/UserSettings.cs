// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Settings;

/// <summary>Editable user preferences. Missing JSON fields retain these defaults.</summary>
[System.Diagnostics.DebuggerDisplay("UserSettings: {SchemaVersion}")]
[System.Diagnostics.DebuggerDisplay("{Theme} {DockEdge}")]
public sealed record UserSettings
{
    /// <summary>Gets the supported schema version.</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>Gets whether qualified desktop takeover is requested.</summary>
    public bool Takeover { get; init; } = true;

    /// <summary>Gets the theme preset name.</summary>
    public string Theme { get; init; } = "System";

    /// <summary>Gets the layout density preset.</summary>
    public string Layout { get; init; } = "Balanced";

    /// <summary>Gets which displays host the shell.</summary>
    public string Displays { get; init; } = "All";

    /// <summary>Gets pinned application identities.</summary>
    public string[] Pins { get; init; } = [];

    /// <summary>Gets whether clipboard history is enabled.</summary>
    public bool ClipboardHistory { get; init; }

    /// <summary>Gets whether connected-drive names can be loaded from and saved to the local database.</summary>
    public bool PersistDriveCache { get; init; } = true;

    /// <summary>Gets the dock screen edge.</summary>
    public string DockEdge { get; init; } = "bottom";

    /// <summary>Gets whether the clock is visible.</summary>
    public bool ShowClock { get; init; } = true;

    /// <summary>Gets whether the dock reserves desktop space.</summary>
    public bool DockReserve { get; init; } = true;

    /// <summary>Gets whether the dock hides automatically.</summary>
    public bool DockAutoHide { get; init; }

    /// <summary>Gets whether Windows-style taskbar applications align left instead of centre.</summary>
    public bool WindowsLeftAligned { get; init; }

    /// <summary>Gets the independent Windows taskbar search presentation.</summary>
    public string WindowsSearch { get; init; } = "Box";

    /// <summary>Gets the bar screen edge.</summary>
    public string BarEdge { get; init; } = "top";

    /// <summary>Gets the emergency Reveal shortcut.</summary>
    public string RevealShortcut { get; init; } = "Ctrl+Shift+F11";

    /// <summary>Gets whether indexed Windows search is used.</summary>
    public bool WindowsIndex { get; init; } = true;

    /// <summary>Gets whether notification access is requested.</summary>
    public bool NotificationAccess { get; init; }

    /// <summary>Gets whether automatic updates are requested.</summary>
    public bool AutomaticUpdates { get; init; }
}
