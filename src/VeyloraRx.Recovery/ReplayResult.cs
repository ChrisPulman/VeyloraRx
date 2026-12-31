// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery;

/// <summary>Separates a retryable journal failure from an unrelated recovery transaction.</summary>
internal enum ReplayResult
{
    /// <summary>The mutex timed out or a surface could not yet be restored.</summary>
    Pending = 0,

    /// <summary>Another owner or session controls this transaction.</summary>
    Denied = 1,

    /// <summary>There are no outstanding taskbar mutations.</summary>
    Complete = 2,

    /// <summary>A retired primary still needs a visible Windows replacement.</summary>
    AwaitingPrimary = 3,
}
