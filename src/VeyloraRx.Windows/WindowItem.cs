// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>A snapshot of a user task. Refresh before displaying current state.</summary>
/// <param name="Handle">Native window handle.</param>
/// <param name="ProcessId">Owning process identifier used to reject stale handles.</param>
/// <param name="Title">Current caption.</param>
/// <param name="ApplicationId">Packaged application identity or executable path.</param>
/// <param name="ExecutablePath">Process image path when accessible.</param>
/// <param name="IsMinimized">Whether the window is iconic.</param>
/// <param name="IsActive">Whether it owns foreground activation.</param>
[System.Diagnostics.DebuggerDisplay("{Title}")]
public sealed record WindowItem(long Handle, uint ProcessId, string Title, string ApplicationId, string ExecutablePath, bool IsMinimized, bool IsActive)
{
    /// <summary>Gets the process creation timestamp, or zero when unavailable.</summary>
    public long ProcessStartTime { get; init; }

    /// <summary>Gets the owning native thread identifier, or zero when unavailable.</summary>
    public uint ThreadId { get; init; }
}
