// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises missing-shell policy through replaceable native boundaries without starting Explorer.</summary>
public class ExplorerAvailabilityTests
{
    /// <summary>A genuinely missing process is launched once and the shell must appear within the bounded poll.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingExplorerLaunchIsVerified()
    {
        const int AppearanceQuery = 3;
        var queries = 0;
        var launches = 0;
        var delays = 0;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () =>
            {
                queries++;
                return queries >= AppearanceQuery ? 1 : 0;
            },
            ExplorerRunning = static () => false,
            StartProcess = _ =>
            {
                launches++;
                return null;
            },
            Delay = _ => delays++,
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations)).IsTrue();
        await Assert.That(launches).IsEqualTo(1);
        await Assert.That(delays).IsEqualTo(1);
    }

    /// <summary>Folder Explorer processes do not prevent restarting a missing desktop shell.</summary>
    /// <param name="appears">Whether the existing Explorer eventually publishes a shell window.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExistingFolderExplorerDoesNotBlockShellRecovery(bool appears)
    {
        var queries = 0;
        var delays = 0;
        var launches = 0;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () =>
            {
                queries++;
                return appears && queries > 1 ? 1 : 0;
            },
            ExplorerRunning = static () => true,
            StartProcess = _ =>
            {
                launches++;
                return null;
            },
            Delay = _ => delays++,
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations)).IsEqualTo(appears);
        await Assert.That(delays).IsEqualTo(appears ? 0 : RecoveryConstants.PollMilliseconds);
        await Assert.That(launches).IsEqualTo(1);
    }

    /// <summary>Native process and wait adapters work with an inert, test-owned child process and event.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NativeWaitAndProcessBoundaries()
    {
        const int DeadlineMilliseconds = 2000;
        var operations = RecoveryNativeOperations.Default;
        using var current = Process.GetCurrentProcess();
        await Assert.That(operations.ProcessAlive(current)).IsTrue();
        await Assert.That(operations.WaitForExit(current, 0)).IsFalse();
        using var ready = new EventWaitHandle(true, EventResetMode.ManualReset);
        await Assert.That(operations.WaitForReady(ready)).IsTrue();
        await Assert.That(operations.Owner()).IsEqualTo(WindowsRecoveryJournalPlatform.CurrentOwner);
        _ = operations.ExplorerRunning();
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe")) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("/d");
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("exit");
        using var child = operations.StartProcess(start)!;
        await Assert.That(operations.WaitForExit(child, DeadlineMilliseconds)).IsTrue();
        await Assert.That(operations.ProcessAlive(child)).IsFalse();
        using var unused = new WindowsRecoveryPlatform();
        await Assert.That(unused.IsGuardAlive).IsFalse();
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable()).IsTrue();
    }
}
