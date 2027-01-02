// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises guard loss while the desktop cannot dispatch a single health tick.</summary>
public sealed class GuardExitTests
{
    /// <summary>Rechecks a captured primary after replay even when its original handle matched.</summary>
    /// <param name="secondaryOnly">Whether the original snapshot lacked a primary taskbar.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ExitVerifiesOriginalPrimary(bool secondaryOnly)
    {
        using var scenario = new RecoveryScenario { SecondaryOnly = secondaryOnly };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        var polls = 0;
        scenario.PrimaryVisible = false;
        scenario.OnDelay = () =>
        {
            polls++;
            scenario.PrimaryVisible = true;
        };

        scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty);
        await Assert.That(polls).IsEqualTo(secondaryOnly ? 0 : 1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HR");
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(session.HasGuardLease).IsFalse();
    }

    /// <summary>Checks that layout operations stop on release without re-reading every Explorer image on every edge.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Lease_WithinLayout_DoesNotReopenExplorer()
    {
        const int Displays = 8;
        const int Checks = 1024;
        using var scenario = new RecoveryScenario { Count = Displays };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.HasGuardLease).IsFalse();
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        var identities = scenario.IdentityChecks;
        var valid = session.HasGuardLease;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var count = 0; count < Checks; count++)
        {
            valid &= session.HasGuardLease;
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(valid).IsTrue();
        await Assert.That(bytes).IsEqualTo(0L);
        await Assert.That(scenario.IdentityChecks).IsEqualTo(identities);
        await Assert.That(session.CheckHealth()).IsTrue();
        await Assert.That(scenario.IdentityChecks).IsEqualTo(identities + Displays);
        scenario.Revoke();
        await Assert.That(session.HasGuardLease).IsFalse();
    }

    /// <summary>Verifies worker replay and a late event from a previous handshake after explicit resume.</summary>
    /// <param name="lostJournal">Whether the peer must recover from its shared intent marker.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Exit_WithoutDesktopTicks_RestoresOnlyCurrentGeneration(bool lostJournal)
    {
        const int VisibleTaskbars = 2;
        using var scenario = new RecoveryScenario { Count = VisibleTaskbars };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        var first = scenario.Guard!;
        await Assert.That(first.EnableRaisingEvents).IsTrue();
        if (lostJournal)
        {
            File.Delete(scenario.Path);
        }

        await Task.Run(() => scenario.Platform.GuardExited(first, EventArgs.Empty));
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HHRR");
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(session.CheckHealth()).IsFalse();
        await Assert.That(session.Resume()).IsTrue();
        scenario.Platform.GuardExited(first, EventArgs.Empty);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HHRRHH");
        await Assert.That(session.CheckHealth()).IsTrue();
        session.Reveal();
        var second = scenario.Guard!;
        scenario.Platform.GuardExited(second, EventArgs.Empty);
        scenario.Platform.Dispose();
        scenario.Platform.GuardExited(second, EventArgs.Empty);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HHRRHHRR");
    }

    /// <summary>Prevents late removal from affecting a resumed generation without blocking the UI.</summary>
    /// <param name="hidden">Whether fullscreen yield already hid the strips.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Exit_BlockedReservationRemovalDefersResume(bool hidden)
    {
        const int TimeoutSeconds = 5;
        const int Bars = 2;
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        using var scenario = new RecoveryScenario { Count = Bars, Withdrawn = hidden };
        using var session = new RecoverySession(scenario.Platform);
        using var waiting = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        var guard = scenario.Guard;
        var released = false;
        (nint Host, int Process) target = default;
        scenario.OnRemoval = (host, process) =>
        {
            target = (host, process);
            waiting.Set();
            released = proceed.Wait(timeout);
        };
        var worker = Task.Run(() => scenario.Platform.GuardExited(guard, EventArgs.Empty));
        try
        {
            await Assert.That(waiting.Wait(timeout)).IsTrue();
            await Assert.That(target).IsEqualTo(((nint)1, 1));
            await Assert.That(scenario.Raised.Count).IsEqualTo(hidden ? 0 : Bars);
            await Assert.That(File.Exists(scenario.Path)).IsFalse();
            await Assert.That(session.CheckHealth()).IsFalse();
            await Assert.That(session.Resume()).IsFalse();
        }
        finally
        {
            proceed.Set();
            await worker;
        }

        await Assert.That(released).IsTrue();
        await Assert.That(session.Resume()).IsTrue();
        scenario.Platform.GuardExited(guard, EventArgs.Empty);
        await Assert.That(scenario.Raised.Count).IsEqualTo(hidden ? 0 : Bars);
        await Assert.That(session.CheckHealth()).IsTrue();
    }

    /// <summary>Retires a missing primary on the exit worker without relying on a UI health tick.</summary>
    /// <param name="missing">Whether the journal disappeared before the guard died.</param>
    /// <returns>Worker completion and assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Exit_DelayedPrimary_RecoversWithoutDesktopTicks(bool missing)
    {
        using var scenario = new RecoveryScenario { PrimaryVisible = false };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.ReplacedHandle = 1;
        if (missing)
        {
            File.Delete(scenario.Path);
        }

        var polls = 0;
        scenario.OnDelay = () =>
        {
            polls++;
            scenario.PrimaryVisible = true;
        };
        await Task.Run(() => scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty));
        await Assert.That(polls).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        scenario.PrimaryVisible = false;
        session.Reveal();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("H");
        await Assert.That(polls).IsEqualTo(1);
    }

    /// <summary>Retries independently after both ordinary replay and the immediate fallback fail.</summary>
    /// <param name="missing">Whether to rely entirely on the surviving snapshot.</param>
    /// <returns>Worker completion and assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Exit_RetriesDelayedShowWithoutHealthTick(bool missing)
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        if (missing)
        {
            File.Delete(scenario.Path);
        }

        scenario.JournalPlatform.Success = false;
        scenario.OnDelay = () => scenario.JournalPlatform.Success = scenario.Fallbacks > 0;
        await Task.Run(() => scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty));
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRRR");
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Checks that a sleeping exit worker releases the handshake and yields to UI recovery.</summary>
    /// <param name="resume">Whether the UI also starts a replacement generation.</param>
    /// <returns>Worker completion and assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Exit_YieldsDuringBackoff(bool resume)
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        using var waiting = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        const int TimeoutSeconds = 5;
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        var released = false;
        scenario.JournalPlatform.Success = false;
        scenario.OnDelay = () =>
        {
            if (scenario.Fallbacks > 0)
            {
                waiting.Set();
                released = proceed.Wait(timeout);
            }
        };
        var worker = Task.Run(() => scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty));
        try
        {
            await Assert.That(waiting.Wait(timeout)).IsTrue();
            scenario.JournalPlatform.Success = true;
            session.Reveal();
            if (resume)
            {
                await Assert.That(session.Resume()).IsTrue();
            }
        }
        finally
        {
            proceed.Set();
            await worker;
        }

        await Assert.That(released).IsTrue();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo(resume ? "HRRRH" : "HRRR");
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(resume);
    }

    /// <summary>Rejects a changed session on the first delayed pass and retains the original intent.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task Exit_DeniedReplayStopsBackoff()
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.Success = false;
        var retries = 0;
        scenario.OnDelay = () =>
        {
            if (scenario.Fallbacks > 0)
            {
                retries++;
                scenario.JournalPlatform.SessionId = 1;
            }
        };
        await Task.Run(() => scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty));
        await Assert.That(retries).IsEqualTo(1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRR");
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        scenario.JournalPlatform.SessionId = 0;
        scenario.JournalPlatform.Success = true;
        session.Reveal();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Retires the journal when the primary appears after initial shell discovery expires.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task Exit_PrimaryAppearsDuringBackoff()
    {
        using var scenario = new RecoveryScenario { PrimaryVisible = false };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.ReplacedHandle = 1;
        var polls = 0;
        scenario.OnDelay = () =>
        {
            polls++;
            scenario.PrimaryVisible = polls > RecoveryConstants.ExplorerPollCount;
        };
        await Task.Run(() => scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty));
        await Assert.That(polls).IsEqualTo(RecoveryConstants.ExplorerPollCount + 1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("H");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>A failed emergency operation must not terminate the surviving owner's process callback.</summary>
    /// <returns>Assertions after the worker completes.</returns>
    [Test]
    public async Task Exit_FallbackAccessFailureRetainsRetry()
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.Success = false;
        scenario.OnFallback = () =>
        {
            scenario.JournalPlatform.Success = true;
            throw new UnauthorizedAccessException();
        };

        await Task.Run(() => scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty));
        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRRR");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(session.HasGuardLease).IsFalse();
    }

    /// <summary>Checks that unresolved surfaces survive the worker's bounded retry for a later UI replay.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Exit_PersistentShowFailure_PreservesIntentForRetry()
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.Success = false;
        scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRRRRRRR");
        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        scenario.JournalPlatform.Success = true;
        await Assert.That(session.CheckHealth()).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }
}
