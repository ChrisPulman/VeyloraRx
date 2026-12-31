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

        /// <summary>Gets or sets whether Explorer lost the posted window.</summary>
        internal bool Replaced { get; set; }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsAlive(RecoveryOwner owner) => false;

        /// <inheritdoc/>
        public bool Matches(RecoveryWindowIdentity window) => !Replaced;

        /// <inheritdoc/>
        public bool SetVisible(RecoveryWindowIdentity window, bool visible) => throw new InvalidOperationException();
    }
}
