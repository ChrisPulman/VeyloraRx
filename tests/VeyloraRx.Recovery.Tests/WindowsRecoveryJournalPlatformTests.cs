// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks read-only process identity without changing the desktop.</summary>
public class WindowsRecoveryJournalPlatformTests
{
    /// <summary>Reading host identity and session should not reopen the process for each replay.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ReusesHostIdentity()
    {
        const int Checks = 1024;
        var platform = new WindowsRecoveryJournalPlatform();
        var owner = WindowsRecoveryJournalPlatform.CurrentOwner;
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        await Assert.That(owner).IsEqualTo(new(process.Id, process.StartTime.ToUniversalTime().Ticks, process.SessionId));
        var valid = true;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < Checks; index++)
        {
            valid &= WindowsRecoveryJournalPlatform.CurrentOwner == owner && platform.SessionId == owner.SessionId;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(valid).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Checks the actual Explorer identity without changing taskbar visibility.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task LiveTaskbarIdentity()
    {
        const int Checks = 1024;
        var handle = NativeMethods.FindWindowEx(0, 0, "Shell_TrayWnd", null);
        await Assert.That(handle).IsNotEqualTo((nint)0);
        var identity = WindowsRecoveryJournalPlatform.Capture(handle);
        var platform = new WindowsRecoveryJournalPlatform();
        var owner = identity.Explorer;
        await Assert.That(platform.Matches(identity)).IsTrue();
        await Assert.That(platform.Matches(identity with { Secondary = true })).IsFalse();
        await Assert.That(platform.Matches(identity with { Explorer = owner with { CreationTicks = 1 } })).IsFalse();
        await Assert.That(platform.Matches(identity with { Explorer = owner with { SessionId = -1 } })).IsFalse();
        await Assert.That(platform.Matches(identity with { Explorer = owner with { ProcessId = int.MaxValue } })).IsFalse();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var valid = true;
        for (var i = 0; i < Checks; i++)
        {
            valid &= platform.Matches(identity);
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(valid).IsTrue();
        await Assert.That(bytes).IsEqualTo(0L);
    }

    /// <summary>Fails closed for unreadable or unrelated processes.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task InvalidNativeIdentity()
    {
        var owner = WindowsRecoveryJournalPlatform.CurrentOwner;
        await Assert.That(NativeMethods.MatchesShellProcess(owner)).IsFalse();
        await Assert.That(NativeMethods.MatchesShellProcess(owner with { ProcessId = int.MaxValue })).IsFalse();
        await Assert.That(NativeMethods.HasSession(uint.MaxValue, 0)).IsFalse();
        await Assert.That(NativeMethods.HasCreationTime(0, 0)).IsFalse();
        await Assert.That(NativeMethods.HasExplorerImage(0)).IsFalse();
    }

    /// <summary>Distinguishes process lifetime reuse and invalid windows without native mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExactProcessLifetime()
    {
        var platform = new WindowsRecoveryJournalPlatform();
        var owner = WindowsRecoveryJournalPlatform.CurrentOwner;
        await Assert.That(platform.SessionId).IsEqualTo(owner.SessionId);
        await Assert.That(platform.IsAlive(owner)).IsTrue();
        await Assert.That(platform.IsAlive(owner with { CreationTicks = 1 })).IsFalse();
        await Assert.That(platform.IsAlive(owner with { ProcessId = int.MaxValue })).IsFalse();
        await Assert.That(WindowsRecoveryJournalPlatform.JournalPath.EndsWith(".journal", StringComparison.Ordinal)).IsTrue();
        var window = new RecoveryWindowIdentity(0, owner, false);
        await Assert.That(platform.Matches(window)).IsFalse();
        await Assert.That(platform.SetVisible(window, false)).IsFalse();
    }

    /// <summary>Inaccessible identities are conservatively live while vanished and invalid process objects are dead.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LookupFailureModes()
    {
        var owner = WindowsRecoveryJournalPlatform.CurrentOwner;
        var vanished = new WindowsRecoveryJournalPlatform(static _ => throw new InvalidOperationException(), static _ => true, static (_, _) => true);
        var denied = new WindowsRecoveryJournalPlatform(static _ => throw new System.ComponentModel.Win32Exception(), static _ => true, static (_, _) => true);
        await Assert.That(vanished.IsAlive(owner)).IsFalse();
        await Assert.That(denied.IsAlive(owner)).IsTrue();
        await Assert.That(static () => new WindowsRecoveryJournalPlatform(null!, static _ => true, static (_, _) => true)).Throws<ArgumentNullException>();
        await Assert.That(static () => new WindowsRecoveryJournalPlatform(System.Diagnostics.Process.GetProcessById, null!, static (_, _) => true)).Throws<ArgumentNullException>();
        await Assert.That(static () => new WindowsRecoveryJournalPlatform(System.Diagnostics.Process.GetProcessById, static _ => true, null!)).Throws<ArgumentNullException>();
    }
}
