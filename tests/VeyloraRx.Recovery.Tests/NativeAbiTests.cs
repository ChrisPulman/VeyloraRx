// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks ABI value transport and exact executable identity with test-owned process resources.</summary>
public class NativeAbiTests
{
    /// <summary>Message fields preserve the Win32 ABI payload and inheritable process handles retain valid ownership.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MessagePayloadAndOwnedHandle()
    {
        var message = new NativeMethods.Message { Window = 1, Id = 1, WParam = 1, LParam = 1, Time = 1, X = 1, Y = 1, Private = 1 };
        await Assert.That(message.Window).IsEqualTo((nint)1);
        await Assert.That(message.Id).IsEqualTo(1U);
        await Assert.That(message.WParam).IsEqualTo((nuint)1);
        await Assert.That(message.LParam).IsEqualTo((nint)1);
        await Assert.That(message.Time).IsEqualTo(1U);
        await Assert.That(message.X).IsEqualTo(1);
        await Assert.That(message.Y).IsEqualTo(1);
        await Assert.That(message.Private).IsEqualTo(1U);
        using var handle = NativeMethods.OpenProcess(RecoveryConstants.QueryProcessAccess, true, (uint)Environment.ProcessId);
        await Assert.That(handle.IsInvalid).IsFalse();
    }

    /// <summary>Unknown module identity and a different executable cannot become a guard parent.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExecutableIdentityMismatch()
    {
        const int DeadlineMilliseconds = 5000;
        var unknown = RecoveryGuard.ResolveOwner(Environment.ProcessId, static _ => Process.GetCurrentProcess(), static _ => null);
        await Assert.That(unknown).IsNull();
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("/d");
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("ping -n 2 127.0.0.1");
        using var child = Process.Start(start)!;
        await Assert.That(RecoveryGuard.ResolveOwner(child.Id)).IsNull();
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromMilliseconds(DeadlineMilliseconds));
        await Assert.That(child.HasExited).IsTrue();
        var owner = WindowsRecoveryJournalPlatform.CurrentOwner;
        var dead = new WindowsRecoveryJournalPlatform(static _ => ExitedProcess(), static _ => true, static (_, _) => true);
        await Assert.That(dead.IsAlive(owner)).IsFalse();
    }

    /// <summary>Returns an already exited, test-owned process object to exercise lifetime observation.</summary>
    /// <returns>An owned exited process object.</returns>
    private static Process ExitedProcess()
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe")) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("/d");
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("exit");
        var process = Process.Start(start)!;
        process.WaitForExit();
        return process;
    }
}
