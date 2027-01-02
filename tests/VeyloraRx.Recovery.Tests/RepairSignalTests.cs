// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.ComponentModel;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks that notification failures do not prevent independent recovery.</summary>
public sealed class RepairSignalTests
{
    /// <summary>Records one simulated taskbar restoration.</summary>
    private const string RestoreCall = "R";

    /// <summary>Names the simulated transaction owner.</summary>
    private static readonly RecoveryOwner Owner = new(1, 1, 0);

    /// <summary>Names a simulated taskbar owned by a separate Explorer process.</summary>
    private static readonly RecoveryWindowIdentity Window = new(1, new(2, 1, 0), false);

    /// <summary>Replays stale intent and checks the shell even when the guard cannot be notified.</summary>
    /// <param name="failureType">The notification boundary failure.</param>
    /// <param name="ownerAlive">Whether the original transaction owner is still alive.</param>
    /// <returns>Recovery and retry assertions.</returns>
    [Test]
    [Arguments(nameof(UnauthorizedAccessException), false)]
    [Arguments(nameof(IOException), false)]
    [Arguments(nameof(Win32Exception), false)]
    [Arguments(nameof(WaitHandleCannotBeOpenedException), false)]
    [Arguments(nameof(UnauthorizedAccessException), true)]
    [Arguments(nameof(IOException), true)]
    [Arguments(nameof(Win32Exception), true)]
    [Arguments(nameof(WaitHandleCannotBeOpenedException), true)]
    public async Task FailedNotificationDoesNotBlockColdRepair(string failureType, bool ownerAlive)
    {
        using var scenario = new GuardScenario();
        scenario.Platform.OwnerAlive = ownerAlive;
        scenario.Platform.ExplorerAlive = true;
        var notify = false;
        var requests = 0;
        var shellChecks = 0;
        string? requestedName = null;
        var operations = new RecoveryNativeOperations
        {
            OpenEvent = name =>
            {
                requests++;
                requestedName = name;
                return notify ? null : throw Failure(failureType);
            },
            ShellWindow = () =>
            {
                shellChecks++;
                return 1;
            },
            PrimaryVisible = static () => true,
            StartProcess = static _ => throw new InvalidOperationException("The simulated shell is available."),
            Delay = static _ => throw new InvalidOperationException("The simulated shell is available."),
        };
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, operations);
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();

        await Assert.That(repair.RestoreExplorer()).IsFalse();
        await Assert.That(requestedName).IsEqualTo(scenario.Journal.RequestName);
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(shellChecks).IsGreaterThan(0);
        await Assert.That(scenario.Platform.Calls).IsEqualTo(ownerAlive ? string.Empty : RestoreCall);
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(ownerAlive);

        scenario.Platform.OwnerAlive = false;
        notify = true;
        await Assert.That(repair.RestoreExplorer()).IsTrue();
        const int BothAttempts = 2;
        await Assert.That(requests).IsEqualTo(BothAttempts);
        await Assert.That(scenario.Platform.Calls).IsEqualTo(RestoreCall);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Checks the request is still signalled when acknowledgement access fails.</summary>
    /// <param name="success">Block access to the success or incomplete signal.</param>
    /// <returns>Guard signal assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BlockedCompletionStillSignalsGuard(bool success)
    {
        using var scenario = new GuardScenario();
        using var request = new EventWaitHandle(false, EventResetMode.ManualReset, scenario.Journal.RequestName);
        using var completed = new EventWaitHandle(false, EventResetMode.ManualReset, scenario.Journal.CompletionName);
        var blocked = success ? scenario.Journal.CompletionName : scenario.Journal.IncompleteName;
        var operations = new RecoveryNativeOperations
        {
            OpenEvent = name => name == blocked
                ? throw new UnauthorizedAccessException()
                : EventWaitHandle.OpenExisting(name),
            ShellWindow = static () => 1,
        };
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, operations);
        await Assert.That(repair.RestoreExplorer()).IsFalse();
        await Assert.That(request.WaitOne(0)).IsTrue();
    }

    /// <summary>Checks both Explorer directory sources without launching a process.</summary>
    /// <returns>Path assertions.</returns>
    [Test]
    public async Task ExplorerPathIsAbsolute()
    {
        const string SystemFolder = @"D:\Windows\System32";
        await Assert.That(NativeMethods.ResolveExplorerPath(@"E:\Windows", SystemFolder)).IsEqualTo(@"E:\Windows\explorer.exe");
        await Assert.That(NativeMethods.ResolveExplorerPath(string.Empty, SystemFolder)).IsEqualTo(@"D:\Windows\explorer.exe");
        await Assert.That(Path.IsPathFullyQualified(NativeMethods.ExplorerPath)).IsTrue();
    }

    /// <summary>Constructs injected failures without reflection.</summary>
    /// <param name="failureType">Failure to simulate.</param>
    /// <returns>The requested failure.</returns>
    private static Exception Failure(string failureType) => failureType switch
    {
        nameof(UnauthorizedAccessException) => new UnauthorizedAccessException(),
        nameof(IOException) => new IOException(),
        nameof(Win32Exception) => new Win32Exception(),
        _ => new WaitHandleCannotBeOpenedException(),
    };
}
