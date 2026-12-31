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

    /// <summary>Gets the shared polling delay.</summary>
    internal Action<int> Delay { get; init; } = Thread.Sleep;

    /// <summary>Rechecks identities after visibility changes and retains only unconfirmed indexes between polls.</summary>
    /// <param name="platform">Identity adapter.</param>
    /// <param name="windows">Verified original surfaces.</param>
    /// <param name="pending">Indexes for accepted requests.</param>
    /// <returns>Whether every original window confirmed visibility before the deadline.</returns>
    internal bool Confirm(IRecoveryJournalPlatform platform, ReadOnlySpan<RecoveryWindowIdentity> windows, Span<int> pending)
    {
        for (var attempt = 0; !pending.IsEmpty; attempt++)
        {
            var remaining = 0;
            foreach (var index in pending)
            {
                var window = windows[index];
                if (Visible((nint)window.Handle) && platform.Matches(window))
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
}
