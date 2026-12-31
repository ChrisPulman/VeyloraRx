// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.MemoryMappedFiles;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises the guard when the process survives a stalled or reassigned host window.</summary>
public sealed class HostLossTests
{
    /// <summary>Only a still-owned window may receive a reveal message. The guard retries independently.</summary>
    /// <param name="loseAt">Failed ownership check, or zero to retain the stalled window.</param>
    /// <param name="expectedProbes">Permitted health probes.</param>
    /// <param name="expectedPosts">Permitted reveal notifications.</param>
    /// <param name="urgent">Whether independent repair intervenes before the watchdog timeout.</param>
    /// <param name="queued">Whether the reveal notification reaches the blocked UI queue.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1, 0, 0, false, true)]
    [Arguments(4, 3, 0, false, true)]
    [Arguments(0, 3, 1, false, true)]
    [Arguments(0, 0, 1, true, true)]
    [Arguments(0, 0, 1, true, false)]
    public async Task RecoversWithUnusableHost(int loseAt, int expectedProbes, int expectedPosts, bool urgent, bool queued)
    {
        const int HostMessage = 0x8001;
        const int HostWindow = 42;
        const int RetryDelayCount = 2;
        var probes = 0;
        var posts = 0;
        var checks = 0;
        long now = 0;
        using var process = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        var operations = new GuardOperations
        {
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, timeout) =>
            {
                now += timeout;
                return urgent ? RecoveryConstants.GuardRequest : RecoveryConstants.WaitTimeout;
            },
            ValidateOwner = (pid, window) => pid == process.Id && window == HostWindow && Interlocked.Increment(ref checks) != loseAt,
            Responds = _ => Interlocked.Increment(ref probes) == 0,
            EmergencyRequested = static () => false,
            PostMessage = (_, _, _, _) => Interlocked.Increment(ref posts) > 0 && queued,
        };
        var retry = RecoveryGuard.Observe(process.SafeHandle, release, (process.Id, HostWindow, HostMessage), operations, request);
        await Assert.That(retry).IsTrue();
        await Assert.That(probes).IsEqualTo(expectedProbes);
        await Assert.That(posts).IsEqualTo(expectedPosts);

        using var scenario = new GuardScenario();
        var owner = new RecoveryOwner(1, 1, 0);
        scenario.Platform.OwnerAlive = true;
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, owner);
        await Assert.That(snapshot.Publish([new(1, owner, false)])).IsTrue();
        await Assert.That(scenario.Journal.Prepare(owner, snapshot.Windows, snapshot)).IsTrue();
        scenario.Platform.OnSet = _ => scenario.Platform.Success = scenario.Delays >= RetryDelayCount;
        await Assert.That(RecoveryGuard.RestoreGuardTransaction(owner, snapshot, HostWindow, scenario.Operations)).IsTrue();
        await Assert.That(snapshot.Pending).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
    }
}
