// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Core;

/// <summary>Classifies launcher input without executing it.</summary>
public static class LauncherPrefix
{
    /// <summary>Gets the mode selected by the first input character.</summary>
    /// <param name="query">Launcher input.</param>
    /// <returns>The matching provider mode.</returns>
    public static LauncherMode Classify(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Length == 0 ? LauncherMode.Applications : query[0] switch
        {
            '>' => LauncherMode.Commands,
            '=' => LauncherMode.Calculation,
            '/' => LauncherMode.Files,
            '@' => LauncherMode.Windows,
            ',' => LauncherMode.Settings,
            ';' => LauncherMode.Clipboard,
            '#' => LauncherMode.Themes,
            '+' => LauncherMode.Add,
            '?' => LauncherMode.Help,
            _ => LauncherMode.Applications,
        };
    }
}
