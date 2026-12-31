// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks grouped show requests against synthetic windows only.</summary>
public sealed class TaskbarBatchTests
{
    /// <summary>Checks the final poll, rejected requests, recycled handles and shared timeout.</summary>
    /// <param name="mode">Window behavior after submission.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("ready")]
    [Arguments("timeout")]
    [Arguments("reject")]
    [Arguments("replaced")]
    public async Task Replay(string mode)
    {
        const int Count = RecoveryConstants.MaximumTaskbars;
        var windows = new RecoveryWindowIdentity[Count];
        var owner = new RecoveryOwner(1, 1, 0);
        for (var index = 0; index < Count; index++)
        {
            windows[index] = new(index + 1, owner, index != 0);
        }

        var posts = 0;
        var delay = 0;
        var valid = true;
        var reads = 0;
        var platform = new AsyncPlatform();
        platform.Batch = new()
        {
            Post = (window, command) =>
            {
                valid &= command == RecoveryConstants.ShowWithoutActivation && window == Count - posts;
                posts++;
                return mode != "reject" || window != Count;
            },
            StillOwned = static (_, _) => true,
            Visible = window =>
            {
                valid &= posts == Count;
                reads++;
                if (window != 1)
                {
                    return true;
                }

                platform.Replaced = mode == "replaced";
                return mode != "timeout" && delay == RecoveryConstants.VisibilityAttempts;
            },
            Delay = milliseconds =>
            {
                valid &= milliseconds == RecoveryConstants.PollMilliseconds;
                delay++;
            },
        };
        using var scenario = new GuardScenario();
        await Assert.That(scenario.Journal.Prepare(owner, windows)).IsTrue();
        await Assert.That(scenario.Journal.Recover(platform)).IsEqualTo(mode == "ready");
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(mode != "ready");
        await Assert.That(posts).IsEqualTo(Count);
        await Assert.That(delay).IsEqualTo(RecoveryConstants.VisibilityAttempts);
        await Assert.That(reads).IsEqualTo(Count + delay - (mode == "reject" ? 1 : 0));
        await Assert.That(valid).IsTrue();
    }

    /// <summary>Confirms lost handles without waiting on retired windows or trusting a failed lookup.</summary>
    /// <param name="mode">How the first surface retires during recovery.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("primary")]
    [Arguments("secondary")]
    [Arguments("rejected")]
    [Arguments("visible")]
    [Arguments("lookup")]
    [Arguments("reused")]
    public async Task MidReplayLoss(string mode)
    {
        var owner = new RecoveryOwner(1, 1, 0);
        const int SecondaryHandle = 2;
        const int RetryReads = 2;
        var secondary = mode == "secondary";
        RecoveryWindowIdentity[] windows = [new(1, owner, false), new(SecondaryHandle, owner, true)];
        var lost = secondary ? SecondaryHandle : 1;
        var delay = 0;
        var reads = 0;
        var platform = new AsyncPlatform();
        platform.Batch = new()
        {
            Post = (handle, _) =>
            {
                if (mode == "rejected" && handle == lost)
                {
                    platform.Gone = lost;
                    return false;
                }

                return true;
            },
            Visible = handle =>
            {
                if (handle != lost)
                {
                    return delay > 0;
                }

                reads++;
                if (mode == "lookup" && reads == 1)
                {
                    throw new System.ComponentModel.Win32Exception();
                }

                platform.Gone = lost;
                return mode == "visible";
            },
            StillOwned = (handle, _) => mode == "reused" || handle != lost,
            Delay = _ => delay++,
        };
        using var scenario = new GuardScenario();
        await Assert.That(scenario.Journal.Prepare(owner, windows)).IsTrue();
        var result = scenario.Journal.Restore(platform, null);
        await Assert.That(result).IsEqualTo(secondary ? ReplayResult.Complete : ReplayResult.AwaitingPrimary);
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(!secondary);
        await Assert.That(delay).IsEqualTo(mode == "reused" ? RecoveryConstants.VisibilityAttempts : 1);
        await Assert.That(reads).IsEqualTo(mode switch
        {
            "rejected" => 0,
            "lookup" => RetryReads,
            "reused" => RecoveryConstants.VisibilityAttempts + 1,
            _ => 1,
        });
    }

    /// <summary>Checks native capability discovery and rejects foreign snapshot sessions before posting.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task Snapshot()
    {
        ITaskbarReplay native = new WindowsRecoveryJournalPlatform();
        await Assert.That(native.Batch).IsNotNull();
        var platform = new AsyncPlatform();
        var operations = new RecoveryNativeOperations { RestoreTaskbars = static _ => true };
        var window = new RecoveryWindowIdentity(1, new(1, 1, 0), false);
        await Assert.That(native.Batch!.StillOwned(0, window.Explorer.ProcessId)).IsFalse();
        operations.RestoreSnapshot(platform, [window]);
        var posts = 0;
        platform.Batch = new() { Post = (_, _) => Interlocked.Increment(ref posts) > 0, Visible = static _ => true };
        platform.Unavailable = true;
        operations.RestoreSnapshot(platform, [window]);
        platform.Unavailable = false;
        operations.RestoreSnapshot(platform, [window, window with { Explorer = new(1, 1, 1) }]);
        await Assert.That(posts).IsZero();
        operations.RestoreSnapshot(platform, [window]);
        await Assert.That(posts).IsEqualTo(1);
    }

    /// <summary>Simulates Explorer ownership during deferred confirmation.</summary>
    private sealed class AsyncPlatform : IRecoveryJournalPlatform, ITaskbarReplay
    {
        /// <inheritdoc/>
        public TaskbarBatch? Batch { get; set; }

        /// <inheritdoc/>
        public int SessionId => Unavailable ? throw new System.ComponentModel.Win32Exception() : 0;

        /// <summary>Gets or sets whether session lookup fails.</summary>
        internal bool Unavailable { get; set; }

        /// <summary>Gets or sets the confirmed retired handle.</summary>
        internal long Gone { get; set; }

        /// <summary>Gets or sets whether Explorer lost the posted window.</summary>
        internal bool Replaced { get; set; }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsAlive(RecoveryOwner owner) => false;

        /// <inheritdoc/>
        public bool IsGone(RecoveryWindowIdentity window) => Gone == window.Handle;

        /// <inheritdoc/>
        public bool Matches(RecoveryWindowIdentity window) => !Replaced && Gone != window.Handle;

        /// <inheritdoc/>
        public bool SetVisible(RecoveryWindowIdentity window, bool visible) => throw new InvalidOperationException();
    }
}
