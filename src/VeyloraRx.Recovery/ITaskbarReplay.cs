// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery;

/// <summary>Optional grouped visibility operations on an asynchronous window platform.</summary>
internal interface ITaskbarReplay
{
    /// <summary>Gets the native batch or null for synchronous adapters.</summary>
    TaskbarBatch? Batch { get; }
}
