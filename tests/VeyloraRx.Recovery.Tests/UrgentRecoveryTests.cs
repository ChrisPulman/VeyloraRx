// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Verifies emergency recovery is independent of optional probes and process startup.</summary>
public sealed class UrgentRecoveryTests
{
    /// <summary>Checks a pending emergency skips even a due synchronous UI responsiveness probe.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task EmergencyBeatsHealthProbe()
    {
        const int ProbePoll = 10;
        const int HostMessage = 0x8002;
        var polls = 0;
        var probes = 0;
        var posts = 0;
        using var owner = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        var operations = new GuardOperations
        {
            WaitForProcess = (_, _) => Interlocked.Increment(ref polls) <= ProbePoll ? RecoveryConstants.WaitTimeout : 0U,
            EmergencyRequested = () => polls == ProbePoll,
            Responds = _ => Interlocked.Increment(ref probes) > 0,
            PostMessage = (_, _, _, _) => Interlocked.Increment(ref posts) > 0,
        };
        RecoveryGuard.Observe(owner.SafeHandle, release, 1, HostMessage, operations);
        await Assert.That(posts).IsEqualTo(1);
        await Assert.That(probes).IsEqualTo(0);
    }

    /// <summary>Checks the journal is replayed even when Windows refuses to start Explorer.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerRefusalCannotBlockReplay()
    {
        using var scenario = new GuardScenario();
        var owner = new RecoveryOwner(1, 1, 0);
        await Assert.That(scenario.Journal.Prepare(owner, [new(1, owner, false)])).IsTrue();
        var callsAtLaunch = string.Empty;
        using var platform = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, new()
        {
            ShellWindow = static () => 0,
            StartProcess = _ =>
            {
                callsAtLaunch = scenario.Platform.Calls;
                throw new Win32Exception();
            },
        });
        await Assert.That(platform.RestoreExplorer()).IsFalse();
        await Assert.That(callsAtLaunch).IsEqualTo("R");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Checks that a disappearing or inaccessible owner cannot arm the guard.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task OwnerLookupRace()
    {
        foreach (var error in new Exception[] { new Win32Exception(), new InvalidOperationException(), new ArgumentException() })
        {
            await Assert.That(RecoveryGuard.ResolveOwner(1, _ => throw error, static p => p.MainModule)).IsNull();
        }
    }
}
