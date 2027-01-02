// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Maps Explorer tab menu commands to their Control chords.</summary>
internal static class ExplorerTabBindings
{
    /// <summary>Open Home.</summary>
    internal const int New = 60;

    /// <summary>Copy the current history.</summary>
    internal const int Duplicate = 61;

    /// <summary>Restore the most recent closed history.</summary>
    internal const int Reopen = 62;

    /// <summary>Cycle right.</summary>
    internal const int Next = 63;

    /// <summary>Cycle left.</summary>
    internal const int Previous = 64;

    /// <summary>Close the active tab.</summary>
    internal const int Close = 65;

    /// <summary>Move the active tab toward the first position.</summary>
    internal const int MoveLeft = 66;

    /// <summary>Move the active tab toward the last position.</summary>
    internal const int MoveRight = 67;

    /// <summary>Keep the active tab and every preceding tab.</summary>
    internal const int CloseRight = 68;

    /// <summary>Keep only the active tab.</summary>
    internal const int CloseOthers = 69;

    /// <summary>One immutable set of menu hints and virtual keys per process.</summary>
    private static readonly (int Command, string Menu, int Key, bool Shift)[] Items =
    [
        Bind(New, "&New tab", "T", false),
        Bind(Duplicate, "&Duplicate tab", "K", true),
        Bind(Reopen, "&Reopen closed tab", "T", true),
        Bind(Next, "Ne&xt tab", "Tab", false),
        Bind(Previous, "&Previous tab", "Tab", true),
        Bind(MoveLeft, "Move tab &left", "Page Up", true),
        Bind(MoveRight, "Move tab ri&ght", "Page Down", true),
        Bind(Close, "&Close tab", "W", false),
    ];

    /// <summary>Gets commands in native menu order.</summary>
    internal static ReadOnlySpan<(int Command, string Menu, int Key, bool Shift)> Commands => Items;

    /// <summary>Matches both modifiers before dispatch, preserving ordinary text editing.</summary>
    /// <param name="key">Control-modified virtual key.</param>
    /// <param name="shift">Whether Shift is down.</param>
    /// <returns>Menu identifier or zero.</returns>
    internal static int FromKey(int key, bool shift)
    {
        foreach (ref readonly var item in Commands)
        {
            if (item.Key == key && item.Shift == shift)
            {
                return item.Command;
            }
        }

        return 0;
    }

    /// <summary>Builds the keyboard hint once when the catalogue loads.</summary>
    /// <param name="command">Menu identifier.</param>
    /// <param name="label">Localized action name.</param>
    /// <param name="key">Letter or named navigation key.</param>
    /// <param name="shift">Whether Shift is required.</param>
    /// <returns>Command definition.</returns>
    private static (int Command, string Menu, int Key, bool Shift) Bind(int command, string label, string key, bool shift)
    {
        const int Tab = 0x09;
        const int PageUp = 0x21;
        const int PageDown = 0x22;
        var code = key switch
        {
            "Tab" => Tab,
            "Page Up" => PageUp,
            "Page Down" => PageDown,
            _ => key[0],
        };
        return (command, string.Concat(label, shift ? "\tCtrl+Shift+" : "\tCtrl+", key), code, shift);
    }
}
