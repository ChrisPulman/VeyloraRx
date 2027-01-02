// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Verifies host repair when the release event cannot notify the independent process.</summary>
public sealed class GuardReleaseTests
{
    /// <summary>Withdrawal before the first guard exists leaves a later handshake usable.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task RevealBeforeHandshake()
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        session.Reveal();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Platform.HasGuardLease).IsFalse();
        await Assert.That(session.Begin(1, RecoveryConstants.FirstApplicationMessage)).IsTrue();
        await Assert.That(session.HasGuardLease).IsTrue();
    }

    /// <summary>Revokes the lease before signalling and repairs taskbars even after a signal failure.</summary>
    /// <param name="failure">Native release failure.</param>
    /// <param name="exited">Whether the guard exit callback initiates recovery.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(nameof(IOException), false)]
    [Arguments(nameof(Win32Exception), true)]
    [Arguments(nameof(ObjectDisposedException), false)]
    [Arguments(nameof(UnauthorizedAccessException), true)]
    public async Task ReleaseFailure(string failure, bool exited)
    {
        const int Taskbars = 2;
        using var scenario = new RecoveryScenario { Count = Taskbars };
        var platform = scenario.Platform;
        using var session = new RecoverySession(platform);
        await Assert.That(session.Begin(1, RecoveryConstants.FirstApplicationMessage)).IsTrue();
        var revoked = false;
        scenario.BeforeRelease = () =>
        {
            revoked = !platform.HasGuardLease;
            throw failure switch
            {
                nameof(IOException) => new IOException(),
                nameof(Win32Exception) => new Win32Exception(),
                nameof(ObjectDisposedException) => new ObjectDisposedException(nameof(EventWaitHandle)),
                _ => new UnauthorizedAccessException(),
            };
        };
        if (exited)
        {
            platform.GuardExited(scenario.Guard, EventArgs.Empty);
        }
        else
        {
            session.Reveal();
        }

        await Assert.That(revoked).IsTrue();
        await Assert.That(platform.HasGuardLease).IsFalse();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HHRR");
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(platform.TakeOver()).IsFalse();
        await Assert.That(session.CheckHealth()).IsFalse();
        scenario.PreviousExited = false;
        await Assert.That(session.Resume()).IsFalse();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HHRR");

        var retried = false;
        scenario.BeforeRelease = () => retried = true;
        scenario.PreviousExited = true;
        await Assert.That(session.Resume()).IsTrue();
        await Assert.That(retried).IsTrue();
        await Assert.That(platform.HasGuardLease).IsTrue();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HHRRHH");
    }
}
