// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Commands owned by a file list with keyboard focus.</summary>
internal enum FileGesture
{
    /// <summary>Leave input to the control.</summary>
    None = 0,

    /// <summary>Select all or clear selection.</summary>
    Select = 1,

    /// <summary>Invert or select matching types.</summary>
    Invert = 2,

    /// <summary>Stage a copy or copy paths.</summary>
    Copy = 3,

    /// <summary>Stage a move.</summary>
    Cut = 4,

    /// <summary>Paste staged or Windows items.</summary>
    Paste = 5,

    /// <summary>Open selected folders in a new window.</summary>
    OpenWindow = 6,

    /// <summary>Enter a new folder name.</summary>
    NewFolder = 7,
}
