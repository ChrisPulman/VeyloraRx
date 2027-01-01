// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Non-disruptive recovery transaction tests.</summary>
public class RecoverySessionTests
{
    /// <summary>First application message.</summary>
    private const uint FirstMessage = 32_768;

    /// <summary>Different application message.</summary>
    private const uint OtherMessage = 32_769;

    /// <summary>Different host window.</summary>
    private const int OtherWindow = 2;

    /// <summary>Invalid protocol exit code.</summary>
    private const int InvalidUsage = 2;

    /// <summary>Rejects invalid host protocol parameters before invoking the platform.</summary>
    /// <param name="window">The test window value.</param>
    /// <param name="message">The test message value.</param>
    /// <returns>A task that checks the recovery result.</returns>
    [Test]
    [Arguments(0, 32_768U)]
    [Arguments(1, 32_767U)]
    [Arguments(1, 49_152U)]
    public async Task InvalidHost(int window, uint message)
    {
        var platform = new FakeRecoveryPlatform();
        using var session = new RecoverySession(platform);
        await Assert.That(session.Begin(window, message)).IsFalse();
        await Assert.That(platform.Calls).IsEqualTo(string.Empty);
    }

    /// <summary>The fast lease check observes guard loss between Explorer checks.</summary>
    /// <returns>Assertions on the platform's default lease policy.</returns>
    [Test]
    public async Task GuardLease_RevokedAfterBegin_ReportsLoss()
    {
        var platform = new FakeRecoveryPlatform();
        using var session = new RecoverySession(platform);
        await Assert.That(session.HasGuardLease).IsFalse();
        await Assert.That(session.Begin(1, FirstMessage)).IsTrue();
        await Assert.That(session.HasGuardLease).IsTrue();
        platform.Guard = false;
        await Assert.That(session.HasGuardLease).IsFalse();
        session.Restore();
        await Assert.That(platform.Calls.EndsWith('R')).IsTrue();
    }

    /// <summary>Every failed prerequisite yields native access.</summary>
    /// <param name="explorer">The Explorer availability.</param>
    /// <param name="guard">The guard readiness.</param>
    /// <param name="takeover">The takeover result.</param>
    /// <returns>A task that checks the recovery result.</returns>
    [Test]
    [Arguments(false, true, true)]
    [Arguments(true, false, true)]
    [Arguments(true, true, false)]
    public async Task FailedPrerequisite(bool explorer, bool guard, bool takeover)
    {
        var platform = new FakeRecoveryPlatform { Explorer = explorer, Guard = guard, Takeover = takeover };
        using var session = new RecoverySession(platform);
        await Assert.That(session.Begin(1, FirstMessage)).IsFalse();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(platform.Calls.EndsWith('R')).IsTrue();
    }

    /// <summary>Thrown initialization failures revoke ownership before propagating the diagnostic.</summary>
    /// <param name="fault">The failing native or journal boundary.</param>
    /// <param name="resume">Whether the failed attempt follows a previously active session.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments('E', false)]
    [Arguments('G', false)]
    [Arguments('T', false)]
    [Arguments('E', true)]
    [Arguments('G', true)]
    [Arguments('T', true)]
    public async Task InitializationExceptionRevealsWindows(char fault, bool resume)
    {
        var platform = new FakeRecoveryPlatform();
        using var session = new RecoverySession(platform);
        if (resume)
        {
            await Assert.That(session.Begin(1, FirstMessage)).IsTrue();
            session.Reveal();
        }

        platform.Fault = fault;
        await Assert.That(() => resume ? session.Resume() : session.Begin(1, FirstMessage)).Throws<IOException>();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(platform.Calls.EndsWith('R')).IsTrue();
    }

    /// <summary>A failed process-health query cannot leave the host latched active.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HealthQueryExceptionRevealsWindows()
    {
        var platform = new FakeRecoveryPlatform();
        using var session = new RecoverySession(platform);
        await Assert.That(session.Begin(1, FirstMessage)).IsTrue();
        platform.Fault = 'H';
        await Assert.That(() => session.CheckHealth()).Throws<IOException>();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(platform.Calls.EndsWith('R')).IsTrue();
    }

    /// <summary>Reveal remains latched until explicit resume re-arms the guard.</summary>
    /// <returns>A task that checks the recovery result.</returns>
    [Test]
    public async Task RevealResumeAndHealth()
    {
        var platform = new FakeRecoveryPlatform();
        using var session = new RecoverySession(platform);
        await Assert.That(session.CheckHealth()).IsFalse();
        await Assert.That(session.Begin(1, FirstMessage)).IsTrue();
        await Assert.That(session.Resume()).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo("EGT");
        await Assert.That(session.Begin(1, FirstMessage)).IsTrue();
        await Assert.That(session.Begin(OtherWindow, FirstMessage)).IsFalse();
        await Assert.That(session.Begin(1, OtherMessage)).IsFalse();
        session.Reveal();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(session.Resume()).IsTrue();
        platform.Guard = false;
        await Assert.That(session.CheckHealth()).IsFalse();
        await Assert.That(session.Resume()).IsFalse();
        platform.Guard = true;
        platform.Takeover = false;
        await Assert.That(session.Resume()).IsFalse();
        platform.Explorer = false;
        await Assert.That(session.Resume()).IsFalse();
        session.Restore();
    }

    /// <summary>Uninitialized and disposed sessions cannot acquire ownership.</summary>
    /// <returns>A task that checks the recovery result.</returns>
    [Test]
    public async Task DisposalIsIdempotent()
    {
        var platform = new FakeRecoveryPlatform();
        var session = new RecoverySession(platform);
        await Assert.That(session.Resume()).IsFalse();
        session.Dispose();
        var calls = platform.Calls;
        session.Dispose();
        await Assert.That(platform.Calls).IsEqualTo(calls);
        await Assert.That(() => session.Begin(1, FirstMessage)).Throws<ObjectDisposedException>();
        await Assert.That(() => session.Resume()).Throws<ObjectDisposedException>();
        await Assert.That(static () => new RecoverySession(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Malformed guard invocations are rejected without registering hotkeys.</summary>
    /// <param name="process">The test process identifier.</param>
    /// <param name="message">The test message identifier.</param>
    /// <param name="token">The test token.</param>
    /// <returns>A task that checks the recovery result.</returns>
    [Test]
    [Arguments(1, 32_768U, "invalid")]
    [Arguments(0, 32_768U, "00000000000000000000000000000000")]
    [Arguments(1, 32_767U, "00000000000000000000000000000000")]
    [Arguments(1, 49_152U, "00000000000000000000000000000000")]
    public async Task InvalidGuard(int process, uint message, string token) =>
        await Assert.That(RecoveryGuard.Run(process, 0, message, token)).IsEqualTo(InvalidUsage);

    /// <summary>Checks a pending reveal skips guard startup while still ensuring Explorer is available.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExternalRevealPreventsMutation()
    {
        using var request = new ManualResetEvent(true);
        var platform = new FakeRecoveryPlatform();
        using var session = new RecoverySession(platform);
        await Assert.That(session.Begin(1, FirstMessage, request)).IsFalse();
        await Assert.That(platform.Calls).IsEqualTo("ER");
        await Assert.That(request.WaitOne(0)).IsTrue();
        _ = request.Reset();
        await Assert.That(session.Begin(1, FirstMessage, request)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo("EREGT");
        await Assert.That(session.Begin(1, FirstMessage, request)).IsTrue();
        _ = request.Set();
        await Assert.That(session.Begin(OtherWindow, FirstMessage, request)).IsFalse();
        await Assert.That(session.IsActive).IsTrue();
        await Assert.That(session.Begin(1, FirstMessage, request)).IsFalse();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(request.WaitOne(0)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo("EREGTR");
    }
}
