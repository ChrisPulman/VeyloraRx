// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises complete ownership transactions through real IPC and durable files without native mutations.</summary>
public class RecoveryOrchestrationTests
{
    /// <summary>Identifies guard death during the handshake or mutation.</summary>
    private const int GuardDeath = 2;

    /// <summary>Identifies an empty mapped taskbar snapshot.</summary>
    private const int EmptySnapshot = 3;

    /// <summary>Identifies an oversized mapped taskbar snapshot.</summary>
    private const int OversizedSnapshot = 4;

    /// <summary>Allows revocation between two simulated taskbars.</summary>
    private const int TwoTaskbars = 2;

    /// <summary>Rolls back when the guard lease ends inside the final visibility call.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LeaseRevokedDuringFinalHide()
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        scenario.JournalPlatform.OnSet = visible =>
        {
            if (!visible)
            {
                scenario.Revoke();
            }
        };
        await Assert.That(session.Begin(1, 0x8001)).IsFalse();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRR");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Checks revocation after the completion marker and during final validation.</summary>
    /// <param name="replacement">Whether the original Explorer identity has changed.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RevocationAtFinalValidation(bool replacement)
    {
        using var scenario = new RecoveryScenario();
        using var request = new ManualResetEvent(false);
        var adapter = scenario.JournalPlatform;
        adapter.OnSet = visible =>
        {
            if (!visible)
            {
                adapter.OnMatch = () =>
                {
                    adapter.OnMatch = null;
                    adapter.Match = !replacement;
                    _ = request.Set();
                };
            }
        };
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        await Assert.That(scenario.Platform.TakeOver(request)).IsFalse();
        await Assert.That(request.WaitOne(0)).IsTrue();
        const int FirstCompletionOffset = 49;
        await Assert.That((await File.ReadAllBytesAsync(scenario.Path))[FirstCompletionOffset]).IsEqualTo((byte)1);
        scenario.Platform.Reveal(1);
        await Assert.That(adapter.Calls).IsEqualTo(replacement ? "H" : "HR");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Stops additional mutations and restores Windows when Reveal races a native hide.</summary>
    /// <param name="count">Number of simulated taskbars.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(TwoTaskbars)]
    public async Task RevealDuringHide(int count)
    {
        using var scenario = new RecoveryScenario { Count = count };
        using var session = new RecoverySession(scenario.Platform);
        using var request = new ManualResetEvent(false);
        scenario.JournalPlatform.OnSet = visible =>
        {
            if (!visible)
            {
                _ = request.Set();
            }
        };
        await Assert.That(session.Begin(1, 0x8001, request)).IsFalse();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(request.WaitOne(0)).IsTrue();
        await Assert.That(scenario.JournalPlatform.Calls.AsSpan().Count('H')).IsEqualTo(1);
        await Assert.That(scenario.JournalPlatform.Calls.EndsWith('R')).IsTrue();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        scenario.JournalPlatform.OnSet = null;
        _ = request.Reset();
        await Assert.That(session.Begin(1, 0x8001, request)).IsTrue();
    }

    /// <summary>Cold start, repeated readiness, reveal and a fresh resume handshake preserve durable ownership.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ColdStartRevealResume()
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        session.Reveal();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(session.Resume()).IsTrue();
        scenario.Alive = false;
        await Assert.That(session.CheckHealth()).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Readiness, process creation and invalid snapshot failures cannot acquire taskbars.</summary>
    /// <param name="mode">The failure scenario.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task GuardPreparationFailure(int mode)
    {
        using var scenario = new RecoveryScenario
        {
            Ready = mode != 0,
            NullProcess = mode == 1,
            Alive = mode != GuardDeath,
            Count = mode switch { EmptySnapshot => 0, OversizedSnapshot => RecoveryConstants.MaximumTaskbars + 1, _ => 1 },
        };
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsFalse();
        await Assert.That(scenario.Platform.TakeOver()).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>A live stale owner and an unresponsive previous guard prevent a new handshake.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CompetingOwnershipAndExitDeadline()
    {
        using var scenario = new RecoveryScenario();
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        scenario.Revoke();
        await Assert.That(scenario.Platform.IsGuardAlive).IsFalse();
        scenario.PreviousExited = false;
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsFalse();
        scenario.PreviousExited = true;
        var owner = new RecoveryOwner(1, 1, 0);
        await Assert.That(scenario.Journal.Prepare(owner, [new(1, new(1, 1, 0), false)])).IsTrue();
        scenario.JournalPlatform.OwnerAlive = true;
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsFalse();
    }

    /// <summary>Failed journal preparation and changed Explorer identity leave native controls untouched.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidatedSnapshotAndConcurrentTransaction()
    {
        using var scenario = new RecoveryScenario();
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.Match = false;
        await Assert.That(scenario.Platform.IsGuardAlive).IsFalse();
        await Assert.That(scenario.Platform.TakeOver()).IsFalse();
        scenario.JournalPlatform.Match = true;
        await Assert.That(scenario.Journal.Prepare(new(1, 1, 0), [new(1, new(1, 1, 0), false)])).IsTrue();
        await Assert.That(scenario.Platform.TakeOver()).IsFalse();
    }

    /// <summary>Revocation, failed hides and guard death during mutation all roll back through the journal.</summary>
    /// <param name="mode">The failure timing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task MutationFailure(int mode)
    {
        using var scenario = new RecoveryScenario { Count = TwoTaskbars };
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.Success = mode != 0;
        scenario.JournalPlatform.OnSet = visible =>
        {
            if (visible)
            {
                return;
            }

            if (mode == 1)
            {
                scenario.Revoke();
            }

            if (mode == GuardDeath)
            {
                scenario.Alive = false;
            }
        };
        await Assert.That(scenario.Platform.TakeOver()).IsFalse();
        scenario.JournalPlatform.Success = true;
        scenario.Platform.Reveal(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>A failed journal discovery withdraws the host and leaves the original recovery evidence intact.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JournalDiscoveryExceptionPreservesEvidence()
    {
        using var scenario = new RecoveryScenario();
        using var session = new RecoverySession(scenario.Platform);
        byte[] original = [0, 0, 0, 0];
        await File.WriteAllBytesAsync(scenario.Path, original, CancellationToken.None);
        await Assert.That(() => session.Begin(1, 0x8001)).Throws<InvalidDataException>();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        var retained = await File.ReadAllBytesAsync(scenario.Path, CancellationToken.None);
        await Assert.That(retained.SequenceEqual(original)).IsTrue();
    }

    /// <summary>A native mutation exception unwinds through the real journal and restores every recorded original surface.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JournalMutationExceptionRestoresOriginalSnapshot()
    {
        using var scenario = new RecoveryScenario { Count = TwoTaskbars };
        using var session = new RecoverySession(scenario.Platform);
        scenario.JournalPlatform.OnSet = static visible =>
        {
            if (!visible)
            {
                throw new IOException("Interrupted taskbar mutation.");
            }
        };
        await Assert.That(() => session.Begin(1, 0x8001)).Throws<IOException>();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("RR");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Corrupt or inaccessible durable recovery still invokes the independent in-memory fallback and surfaces failure.</summary>
    /// <param name="unauthorized">Whether the fake OS rejects restoration with an access error.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RestoreErrorFallback(bool unauthorized)
    {
        using var scenario = new RecoveryScenario();
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        await Assert.That(scenario.Platform.TakeOver()).IsTrue();
        if (unauthorized)
        {
            scenario.JournalPlatform.OnSet = static _ => throw new UnauthorizedAccessException();
            await Assert.That(() => scenario.Platform.Reveal(1)).Throws<UnauthorizedAccessException>();
            scenario.JournalPlatform.OnSet = null;
        }
        else
        {
            File.WriteAllBytes(scenario.Path, [0, 0, 0, 0]);
            await Assert.That(() => scenario.Platform.Reveal(1)).Throws<InvalidDataException>();
            File.Delete(scenario.Path);
        }

        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        scenario.Platform.Reveal(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Rejects a changed role even when both role bytes are valid and the host still owns the journal.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ChangedJournalStopsTakeoverAndRestoresOriginalSnapshot()
    {
        const int FirstRole = 48;
        using var scenario = new RecoveryScenario { Count = TwoTaskbars };
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        var altered = false;
        scenario.JournalPlatform.OnSet = _ =>
        {
            if (!altered)
            {
                var bytes = File.ReadAllBytes(scenario.Path);
                bytes[FirstRole] = 1;
                File.WriteAllBytes(scenario.Path, bytes);
                altered = true;
            }
        };
        await Assert.That(scenario.Platform.TakeOver()).IsFalse();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("H");
        await Assert.That(() => scenario.Platform.Reveal(1)).Throws<InvalidDataException>();
        await Assert.That(scenario.Fallbacks).IsEqualTo(TwoTaskbars);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        File.Delete(scenario.Path);
        scenario.Platform.Reveal(1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRR");
    }

    /// <summary>Storage I/O failure also restores the verified in-memory snapshot before surfacing the error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IoRestoreErrorFallback()
    {
        using var scenario = new RecoveryScenario();
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        await Assert.That(scenario.Platform.TakeOver()).IsTrue();
        scenario.JournalPlatform.OnSet = static _ => throw new IOException();
        await Assert.That(() => scenario.Platform.Reveal(1)).Throws<IOException>();
        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        scenario.JournalPlatform.OnSet = null;
        scenario.Platform.Reveal(1);
    }

    /// <summary>Yields ownership when a secondary handle is recycled while the guard is healthy.</summary>
    /// <param name="unresolved">Whether the original Explorer process might still own the surface.</param>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReplacementWithdrawsOwnership(bool unresolved)
    {
        const int SecondaryHandle = 2;
        using var scenario = new RecoveryScenario { Count = TwoTaskbars };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.ReplacedHandle = SecondaryHandle;
        scenario.JournalPlatform.ExplorerAlive = unresolved;
        await Assert.That(session.HasGuardLease).IsTrue();
        await Assert.That(session.CheckHealth()).IsFalse();
        await Assert.That(session.IsActive).IsFalse();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HHR");
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(unresolved);
        scenario.JournalPlatform.ExplorerAlive = false;
        session.Restore();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }
}
