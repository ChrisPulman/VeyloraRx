// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.InteropServices;
using RecoveryNative = VeyloraRx.Recovery.NativeMethods;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Uses only an invisible, test-owned HWND to exercise native identity and responsiveness.</summary>
public partial class PrivateWindowTests
{
    /// <summary>Standard window class used for private, non-taskbar handles.</summary>
    private const string WindowClass = "STATIC";

    /// <summary>Checks the real guard send against a test-owned thread without a message pump.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task StalledWindowInterruptsNativeProbe()
    {
        const uint Popup = 0x80000000;
        const int Seconds = 10;
        const uint Reveal = 0x8001;
        var timeout = TimeSpan.FromSeconds(Seconds);
        using var resume = new ManualResetEventSlim();
        var ready = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool RunWindow()
        {
            var handle = NativeMethods.CreateWindowEx(0, WindowClass, string.Empty, Popup, 0, 0, 1, 1, 0, 0, 0, 0);
            ready.SetResult(handle);
            _ = resume.Wait(timeout);
            return NativeMethods.DestroyWindow(handle);
        }

        var worker = Task.Factory.StartNew(RunWindow, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        var calls = 0;
        var posts = 0;
        var now = 0L;
        var responded = true;
        var operations = new GuardOperations
        {
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, delay) =>
            {
                now += delay;
                return calls == 0 ? RecoveryConstants.WaitTimeout : 0U;
            },
            EmergencyRequested = static () => false,
            Responds = target =>
            {
                calls++;
                _ = request.Set();
                responded = RecoveryNative.Responds(target);
                now += RecoveryConstants.ProbeSliceMilliseconds;
                return responded;
            },
            PostMessage = (_, _, _, _) => Interlocked.Increment(ref posts) > 0,
        };
        try
        {
            var window = await ready.Task.WaitAsync(timeout);
            _ = RecoveryGuard.Observe(process.SafeHandle, release, (process.Id, window, Reveal), operations, request);
        }
        finally
        {
            resume.Set();
            await Assert.That(await worker.WaitAsync(timeout)).IsTrue();
        }

        await Assert.That(responded).IsFalse();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(posts).IsEqualTo(1);
    }

    /// <summary>Exercises a non-taskbar class in the original live process without showing the window.</summary>
    /// <returns>Asynchronous journal assertions.</returns>
    [Test]
    public async Task ReusedHandleRequiresReplacementPrimary()
    {
        const uint Popup = 0x80000000;
        using var scenario = new GuardScenario();
        var platform = new WindowsRecoveryJournalPlatform();
        var window = NativeMethods.CreateWindowEx(0, WindowClass, string.Empty, Popup, 0, 0, 1, 1, 0, 0, 0, 0);
        var prepared = false;
        var retained = false;
        var destroyed = false;
        var visible = false;
        var shell = new RecoveryNativeOperations { ShellWindow = static () => 1, PrimaryVisible = () => visible };
        ReplayResult missing;
        ReplayResult replaced;
        try
        {
            var captured = WindowsRecoveryJournalPlatform.Capture(window);
            prepared = scenario.Journal.Prepare(captured.Explorer, [captured]);
            missing = scenario.Journal.Restore(platform, captured.Explorer, native: shell);
            retained = File.Exists(scenario.Path);
            visible = true;
            replaced = scenario.Journal.Restore(platform, captured.Explorer, native: shell);
        }
        finally
        {
            destroyed = NativeMethods.DestroyWindow(window);
        }

        await Assert.That(prepared).IsTrue();
        await Assert.That(missing).IsEqualTo(ReplayResult.AwaitingPrimary);
        await Assert.That(retained).IsTrue();
        await Assert.That(replaced).IsEqualTo(ReplayResult.Complete);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(destroyed).IsTrue();
    }

    /// <summary>Rejects another window class even when its exact process lifetime is known.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PrivateWindowIsNeverMistakenForExplorer()
    {
        const uint Popup = 0x80000000;
        var window = NativeMethods.CreateWindowEx(0, WindowClass, string.Empty, Popup, 0, 0, 1, 1, 0, 0, 0, 0);
        var responsive = false;
        var secondary = true;
        var matches = true;
        var injectedMatches = false;
        var changedWithoutIdentity = false;
        var deniedMatches = false;
        var wrongLifetime = true;
        var wrongClass = true;
        var simulatedVisible = false;
        RecoveryWindowIdentity captured = default;
        var destroyed = false;
        var retained = false;
        var reused = false;
        var expired = false;
        try
        {
            responsive = RecoveryNative.Responds(window);
            secondary = RecoveryNative.IsSecondaryTaskbar(window);
            captured = WindowsRecoveryJournalPlatform.Capture(window);
            matches = new WindowsRecoveryJournalPlatform().Matches(captured);
            var isolated = new WindowsRecoveryJournalPlatform(System.Diagnostics.Process.GetProcessById, static _ => true, static (_, _) => true);
            injectedMatches = isolated.Matches(captured) && !isolated.IsGone(captured);
            var denied = new WindowsRecoveryJournalPlatform(
                static _ => throw new System.ComponentModel.Win32Exception(),
                static _ => true,
                (_, _) => changedWithoutIdentity = true);
            deniedMatches = denied.SetVisible(captured, false);
            retained = !denied.IsGone(captured);
            reused = isolated.IsGone(captured with { Explorer = captured.Explorer with { ProcessId = int.MaxValue } });
            expired = isolated.IsGone(captured with { Explorer = captured.Explorer with { CreationTicks = 1 } });
            wrongLifetime = isolated.Matches(captured with { Explorer = captured.Explorer with { CreationTicks = 1 } });
            wrongClass = isolated.Matches(captured with { Secondary = true });
            simulatedVisible = isolated.SetVisible(captured, true);
        }
        finally
        {
            destroyed = NativeMethods.DestroyWindow(window);
        }

        await Assert.That(window != 0).IsTrue();
        await Assert.That(responsive).IsTrue();
        await Assert.That(secondary).IsFalse();
        await Assert.That(captured.Explorer).IsEqualTo(WindowsRecoveryJournalPlatform.CurrentOwner);
        await Assert.That(matches).IsFalse();
        await Assert.That(injectedMatches).IsTrue();
        await Assert.That(deniedMatches).IsFalse();
        await Assert.That(changedWithoutIdentity).IsFalse();
        await Assert.That(wrongLifetime).IsFalse();
        await Assert.That(wrongClass).IsFalse();
        await Assert.That(simulatedVisible).IsTrue();
        await Assert.That(destroyed).IsTrue();
        await Assert.That(retained).IsTrue();
        await Assert.That(reused).IsTrue();
        await Assert.That(expired).IsTrue();
        await VerifyRetirement(new(), captured);
    }

    /// <summary>Verifies a removed surface cannot block replay while its process is still alive.</summary>
    /// <param name="platform">Real Win32 lifetime checks.</param>
    /// <param name="captured">Window destroyed by the private test.</param>
    /// <returns>Asynchronous journal checks.</returns>
    private static async Task VerifyRetirement(WindowsRecoveryJournalPlatform platform, RecoveryWindowIdentity captured)
    {
        await Assert.That(platform.IsGone(captured)).IsTrue();
        using var scenario = new GuardScenario();
        await Assert.That(scenario.Journal.Prepare(captured.Explorer, [captured])).IsTrue();
        await Assert.That(scenario.Journal.RestoreOwned(platform, captured.Explorer)).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        var ready = new RecoveryNativeOperations { ShellWindow = static () => 1, PrimaryVisible = static () => true };
        await Assert.That(scenario.Journal.Restore(platform, captured.Explorer, native: ready)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Owns test-only bindings for invisible windows and never registers global shortcuts.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Creates an invisible test-owned standard-class window.</summary>
        /// <param name="extended">Extended styles.</param>
        /// <param name="className">Standard Windows class.</param>
        /// <param name="title">Empty test title.</param>
        /// <param name="style">Invisible popup style.</param>
        /// <param name="x">Horizontal position.</param>
        /// <param name="y">Vertical position.</param>
        /// <param name="width">Test width.</param>
        /// <param name="height">Test height.</param>
        /// <param name="parent">No parent.</param>
        /// <param name="menu">No menu.</param>
        /// <param name="instance">Default module.</param>
        /// <param name="parameter">No creation data.</param>
        /// <returns>The test-owned window.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        internal static partial nint CreateWindowEx(uint extended, string className, string title, uint style,
            int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

        /// <summary>Destroys the window on the thread that created it.</summary>
        /// <param name="window">The test-owned window.</param>
        /// <returns>Whether the window was destroyed.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DestroyWindow(nint window);
    }
}
