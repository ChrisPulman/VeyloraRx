// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Core;

/// <summary>Identifies a shell surface.</summary>
public enum ShellPage
{
    /// <summary>No open surface.</summary>
    Closed = 0,
    /// <summary>Launcher surface.</summary>
    Search = 1,
    /// <summary>Window switcher.</summary>
    Windows = 2,
    /// <summary>Device controls.</summary>
    Controls = 3,
    /// <summary>Preferences surface.</summary>
    Settings = 4,
    /// <summary>Clipboard history.</summary>
    Clipboard = 5,
    /// <summary>File shelf.</summary>
    Shelf = 6,
    /// <summary>Plans surface.</summary>
    Plans = 7,
    /// <summary>Notifications surface.</summary>
    Notifications = 8,
    /// <summary>Power actions.</summary>
    Power = 9,
    /// <summary>Help surface.</summary>
    Help = 10,
    /// <summary>Pinned items.</summary>
    Pins = 11,
    /// <summary>Calendar surface.</summary>
    Calendar = 12,
    /// <summary>Workspace arrangements, sizing and monitor selection.</summary>
    Layouts = 13,

    /// <summary>Provides direct access to Windows and its settings.</summary>
    Access = 14,

    /// <summary>Displays recent CPU, memory and power readings.</summary>
    Performance = 15,

    /// <summary>Chooses a work-area zone for one selected window.</summary>
    Snap = 16,

    /// <summary>Virtual directory listing and file actions.</summary>
    Files = 17,
}
