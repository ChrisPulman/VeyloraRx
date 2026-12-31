// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Transfer and availability states reported by Windows.</summary>
internal enum SyncMark
{
    /// <summary>No provider signal.</summary>
    None = 0,

    /// <summary>Placeholder without local content.</summary>
    Online = 1,

    /// <summary>Content is available locally.</summary>
    Local = 2,

    /// <summary>Always available offline.</summary>
    Pinned = 3,

    /// <summary>Transfer requested.</summary>
    Pending = 4,

    /// <summary>Transfer in progress.</summary>
    Syncing = 5,

    /// <summary>Transfer paused.</summary>
    Paused = 6,

    /// <summary>Excluded from synchronization.</summary>
    Excluded = 7,

    /// <summary>Attention required.</summary>
    Warning = 8,

    /// <summary>Provider-reported failure.</summary>
    Failed = 9,
}
