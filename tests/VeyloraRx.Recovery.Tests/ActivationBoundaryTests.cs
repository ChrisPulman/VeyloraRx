// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks independent recovery events delivered during the last takeover operation.</summary>
public sealed class ActivationBoundaryTests
{
    /// <summary>Revokes ownership when Reveal arrives during the final visibility change.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RevealDuringTakeoverRestoresWindows()
    {
        using var request = new ManualResetEvent(false);
        var platform = new FakeRecoveryPlatform { DuringTakeover = () => _ = request.Set() };
        using var session = new RecoverySession(platform);
        await Assert.That(session.Begin(1, RecoveryConstants.FirstApplicationMessage, request)).IsFalse();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(platform.Calls).IsEqualTo("EGTR");
        await Assert.That(request.WaitOne(0)).IsTrue();
    }

    /// <summary>Revokes ownership when the independent guard disappears during takeover.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task GuardLossDuringTakeoverRestoresWindows()
    {
        var platform = new FakeRecoveryPlatform();
        platform.DuringTakeover = () => platform.Guard = false;
        using var session = new RecoverySession(platform);
        await Assert.That(session.Begin(1, RecoveryConstants.FirstApplicationMessage)).IsFalse();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(platform.Calls).IsEqualTo("EGTR");
    }

    /// <summary>Restores surfaces before propagating a failure of the final lease query.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FinalLeaseFailureRestoresWindows()
    {
        var platform = new FakeRecoveryPlatform();
        platform.DuringTakeover = () => platform.Fault = 'H';
        using var session = new RecoverySession(platform);
        await Assert.That(() => session.Begin(1, RecoveryConstants.FirstApplicationMessage)).Throws<IOException>();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(platform.Calls).IsEqualTo("EGTR");
    }
}
