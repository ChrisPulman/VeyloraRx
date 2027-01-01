// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Shares file command keys between menu hints and keyboard routing.</summary>
internal static class FileGestureBindings
{
    /// <summary>Control key for <see cref="FileGesture.Select"/>.</summary>
    internal const string Select = "A";

    /// <summary>Control key for <see cref="FileGesture.Invert"/>.</summary>
    internal const string Invert = "I";

    /// <summary>Control key for <see cref="FileGesture.Copy"/>.</summary>
    internal const string Copy = "C";

    /// <summary>Control key for <see cref="FileGesture.Cut"/>.</summary>
    internal const string Cut = "X";

    /// <summary>Control key for <see cref="FileGesture.Paste"/>.</summary>
    internal const string Paste = "V";

    /// <summary>Resolves the same keys displayed by native command menus.</summary>
    /// <param name="key">The pressed virtual key.</param>
    /// <returns>The command, or none for an unassigned key.</returns>
    internal static FileGesture FromKey(int key) => key switch
    {
        _ when key == Select[0] => FileGesture.Select,
        _ when key == Invert[0] => FileGesture.Invert,
        _ when key == Copy[0] => FileGesture.Copy,
        _ when key == Cut[0] => FileGesture.Cut,
        _ when key == Paste[0] => FileGesture.Paste,
        _ => FileGesture.None,
    };
}
