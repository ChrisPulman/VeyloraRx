// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Core;

/// <summary>Launcher search providers.</summary>
public enum LauncherMode
{
    /// <summary>Application search.</summary>
    Applications = 0,
    /// <summary>Command search.</summary>
    Commands = 1,
    /// <summary>Calculator surface.</summary>
    Calculation = 2,
    /// <summary>File search.</summary>
    Files = 3,
    /// <summary>Window search.</summary>
    Windows = 4,
    /// <summary>Settings search.</summary>
    Settings = 5,
    /// <summary>Clipboard search.</summary>
    Clipboard = 6,
    /// <summary>Theme search.</summary>
    Themes = 7,
    /// <summary>Add item.</summary>
    Add = 8,
    /// <summary>Help search.</summary>
    Help = 9,
}
