// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks watchdog timing with simulated probes and a monotonic clock.</summary>
public sealed class ProbeBudgetTests
{
    /// <summary>Counts a full unsuccessful time budget as one watchdog failure.</summary>
    /// <param name="sliceDuration">Elapsed time for each simulated call.</param>
    /// <param name="responsiveAt">Single successful call, or zero for an unresponsive host.</param>
    /// <param name="expectedProbes">Number of calls before the watchdog revokes the host.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(40, 0, 18)]
    [Arguments(50, 0, 18)]
    [Arguments(50, 12, 30)]
    [Arguments(350, 0, 3)]
    public async Task WatchdogCountsTimeBudgets(int sliceDuration, int responsiveAt, int expectedProbes)
    {
        const int HostMessage = 0x8001;
        const int ExtraCalls = 2;
        using var owner = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        var now = 0L;
        var probes = 0;
        var revoked = false;
        var posts = 0;
        var waits = 0;
        var operations = new GuardOperations
        {
            ValidateOwner = static (_, _) => true,
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, milliseconds) =>
            {
                waits++;
                now += milliseconds;
                return probes > expectedProbes + ExtraCalls ? 0U : RecoveryConstants.WaitTimeout;
            },
            Responds = _ =>
            {
                now += sliceDuration;
                probes++;
                return probes == responsiveAt;
            },
            EmergencyRequested = static () => false,
            PostMessage = (_, _, _, _) =>
            {
                revoked = release.WaitOne(0);
                posts++;
                return false;
            },
        };
        var recovered = RecoveryGuard.Observe(owner.SafeHandle, release, (owner.Id, 1, HostMessage), operations, request);
        await Assert.That(recovered).IsTrue();
        await Assert.That(probes).IsEqualTo(expectedProbes);
        await Assert.That(revoked).IsTrue();
        await Assert.That(posts).IsEqualTo(1);
        const int FailedRounds = 3;
        const int InterruptedRounds = 5;
        await Assert.That(waits).IsEqualTo(responsiveAt == 0 ? FailedRounds : InterruptedRounds);
    }
}
