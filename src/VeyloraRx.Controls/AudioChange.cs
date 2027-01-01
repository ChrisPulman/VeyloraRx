// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls;

/// <summary>Explicit playback requests bound to the displayed output device.</summary>
public enum AudioChange
{
    /// <summary>Mute the playback endpoint.</summary>
    Mute = 0,

    /// <summary>Restore playback.</summary>
    Unmute = 1,

    /// <summary>Increase by one endpoint step.</summary>
    Louder = 2,

    /// <summary>Decrease by one endpoint step.</summary>
    Quieter = 3,
}
