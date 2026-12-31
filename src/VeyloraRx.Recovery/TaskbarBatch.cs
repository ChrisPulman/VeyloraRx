// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery;

/// <summary>Posts independent show requests before waiting for any Explorer window.</summary>
[System.Diagnostics.DebuggerDisplay("Taskbar replay")]
internal sealed class TaskbarBatch
{
    /// <summary>Gets the asynchronous window request.</summary>
    internal Func<nint, int, bool> Post { get; init; } = NativeMethods.ShowWindow;

    /// <summary>Gets the visibility check.</summary>
    internal Func<nint, bool> Visible { get; init; } = NativeMethods.IsWindowVisible;

    /// <summary>Gets a cheap hint that an invisible handle still belongs to the expected process.</summary>
    internal Func<nint, int, bool> StillOwned { get; init; } = static (handle, expected) =>
    {
        _ = NativeMethods.GetWindowThreadProcessId(handle, out var process);
        return process == (uint)expected;
    };

    /// <summary>Gets the shared polling delay.</summary>
    internal Action<int> Delay { get; init; } = Thread.Sleep;

    /// <summary>Rechecks identities after visibility changes and retains only unconfirmed indexes between polls.</summary>
    /// <param name="platform">Identity adapter.</param>
    /// <param name="windows">Verified original surfaces.</param>
    /// <param name="pending">Indexes for accepted requests.</param>
    /// <param name="retiredPrimary">Accumulates verified primary loss across submission and confirmation.</param>
    /// <returns>Whether every original window confirmed visibility or retirement before the deadline.</returns>
    internal bool Confirm(IRecoveryJournalPlatform platform, ReadOnlySpan<RecoveryWindowIdentity> windows, Span<int> pending, ref bool retiredPrimary)
    {
        for (var attempt = 0; !pending.IsEmpty; attempt++)
        {
            var remaining = 0;
            foreach (var index in pending)
            {
                if (Confirmed(platform, windows[index], attempt == RecoveryConstants.VisibilityAttempts, ref retiredPrimary))
                {
                    continue;
                }

                pending[remaining] = index;
                remaining++;
            }

            if (remaining == 0)
            {
                break;
            }

            if (attempt == RecoveryConstants.VisibilityAttempts)
            {
                return false;
            }

            pending = pending[..remaining];
            Delay(RecoveryConstants.PollMilliseconds);
        }

        return true;
    }

    /// <summary>Checks visibility and retirement independently for one posted surface.</summary>
    /// <param name="platform">Exact identity and lifetime checks.</param>
    /// <param name="window">Original taskbar identity.</param>
    /// <param name="final">Whether to check for PID reuse even for a hidden same-process handle.</param>
    /// <param name="retiredPrimary">Whether a replacement primary must be found.</param>
    /// <returns>Whether this surface can leave the pending set.</returns>
    private bool Confirmed(IRecoveryJournalPlatform platform, in RecoveryWindowIdentity window, bool final, ref bool retiredPrimary)
    {
        try
        {
            if (Visible((nint)window.Handle))
            {
                if (platform.Matches(window))
                {
                    return true;
                }
            }
            else if (!final && StillOwned((nint)window.Handle, window.Explorer.ProcessId))
            {
                return false;
            }

            if (platform.IsGone(window))
            {
                retiredPrimary |= !window.Secondary;
                return true;
            }
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            System.Diagnostics.Trace.TraceWarning("Taskbar confirmation failed ({0})", error.NativeErrorCode);
        }

        return false;
    }
}
