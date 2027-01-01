// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Ipc;

/// <summary>Closed command vocabulary shared by clients and the shell.</summary>
public enum CommandTopic
{
    /// <summary>The unknown topic.</summary>
    Unknown = 0,
    /// <summary>The status topic.</summary>
    Status = 1,
    /// <summary>The stop topic.</summary>
    Stop = 2,
    /// <summary>The settings topic.</summary>
    Settings = 3,
    /// <summary>The theme topic.</summary>
    Theme = 4,
    /// <summary>The dock topic.</summary>
    Dock = 5,
    /// <summary>The controls topic.</summary>
    Controls = 6,
    /// <summary>The keys topic.</summary>
    Keys = 7,
    /// <summary>The run topic.</summary>
    Run = 8,
    /// <summary>The search topic.</summary>
    Search = 9,
    /// <summary>The notify topic.</summary>
    Notify = 10,
    /// <summary>The notifications topic.</summary>
    Notifications = 11,
    /// <summary>The timer topic.</summary>
    Timer = 12,
    /// <summary>The todo topic.</summary>
    Todo = 13,
    /// <summary>The event topic.</summary>
    Event = 14,
    /// <summary>The switch topic.</summary>
    Switch = 15,
    /// <summary>The windows topic.</summary>
    Windows = 16,
    /// <summary>The apps topic.</summary>
    Apps = 17,
    /// <summary>The power topic.</summary>
    Power = 18,
    /// <summary>The reveal topic.</summary>
    Reveal = 19,
    /// <summary>The resume topic.</summary>
    Resume = 20,
    /// <summary>The restore topic.</summary>
    Restore = 21,
    /// <summary>The diagnose topic.</summary>
    Diagnose = 22,
    /// <summary>The quit topic.</summary>
    Quit = 23,
    /// <summary>The layout topic.</summary>
    Layout = 24,
    /// <summary>The displays topic.</summary>
    Displays = 25,
    /// <summary>The layouts topic.</summary>
    Layouts = 26,
    /// <summary>The clipboard topic.</summary>
    Clipboard = 27,
    /// <summary>The shelf topic.</summary>
    Shelf = 28,
    /// <summary>The calendar topic.</summary>
    Calendar = 29,
    /// <summary>The helppanel topic.</summary>
    HelpPanel = 30,
    /// <summary>The access topic.</summary>
    Access = 31,
    /// <summary>Opens a registered Explorer destination.</summary>
    Folder = 32,

    /// <summary>Opens the native VeyloraRx file browser.</summary>
    Files = 33,

    /// <summary>Opens the resource and battery panel.</summary>
    Performance = 34,

    /// <summary>Opens the plans panel without creating an item.</summary>
    Plans = 35,

    /// <summary>Opens pinned applications.</summary>
    Pins = 36,

    /// <summary>Opens a registered Windows Control Panel item.</summary>
    Panel = 37,

    /// <summary>Opens one registered Windows Settings page by its catalogue identifier.</summary>
    SettingsPage = 38,

    /// <summary>Opens one registered Windows administration or diagnostic tool.</summary>
    Tool = 39,
}
