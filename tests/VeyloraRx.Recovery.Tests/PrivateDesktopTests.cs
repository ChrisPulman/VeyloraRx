// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using RecoveryNative = VeyloraRx.Recovery.NativeMethods;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises real native success paths on a private desktop that is never activated or displayed.</summary>
public partial class PrivateDesktopTests
{
    /// <summary>F24 registration, window visibility and guard handshake stay entirely on an undisplayed desktop.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NativeGuardOnPrivateDesktop()
    {
        const uint AllAccess = 0x10000000;
        var name = $"VeyloraRxTest{Guid.NewGuid():N}";
        var desktop = NativeMethods.CreateDesktop(name, null, 0, 0, AllAccess, 0);
        var passed = false;
        Exception? failure = null;
        try
        {
            var worker = new Thread(() =>
            {
                try
                {
                    passed = ExerciseDesktop(desktop);
                }
                catch (Exception error)
                {
                    failure = error;
                }
            });
            worker.Start();
            worker.Join();
        }
        finally
        {
            _ = NativeMethods.CloseDesktop(desktop);
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        await Assert.That(passed).IsTrue();
    }

    /// <summary>Runs native operations only after binding a fresh thread to its private desktop.</summary>
    /// <param name="desktop">The test-owned undisplayed desktop.</param>
    /// <returns>Whether all native postconditions held.</returns>
    private static bool ExerciseDesktop(nint desktop)
    {
        const uint Popup = 0x80000000;
        const uint F24 = 0x87;
        const int Message = 0x8001;
        if (desktop == 0 || !NativeMethods.SetThreadDesktop(desktop))
        {
            return false;
        }

        var window = NativeMethods.CreateWindowEx(0, "STATIC", string.Empty, Popup, 0, 0, 1, 1, 0, 0, 0, 0);
        try
        {
            var visible = ExerciseVisibility(window);
            var identity = ExerciseSessions(window);
            var messages = ExerciseReveal(window, Message);
            using var scenario = new GuardScenario();
            using var release = EventWaitHandle.OpenExisting($"Local\\VeyloraRx.Release.{scenario.Token}");
            _ = release.Set();
            var options = new GuardOperations
            {
                Taskbars = () => [window],
                HotKeyVirtualKey = F24,
                HotKeyModifiers = 0,
                Journal = scenario.Journal,
                JournalPlatform = scenario.Platform,
                Native = new() { ShellWindow = static () => 1, PrimaryVisible = static () => true },
            };
            var conflictOwned = RecoveryNative.RegisterHotKey(0, 1, 0, F24);
            var conflict = RecoveryGuard.Run(Environment.ProcessId, window, Message, scenario.Token, options);
            var unregistered = RecoveryNative.UnregisterHotKey(0, 1);
            var completed = RecoveryGuard.Run(Environment.ProcessId, window, Message, scenario.Token, options);
            var invalidUnregister = RecoveryNative.UnregisterHotKey(0, 1);
            return visible && identity && messages && conflictOwned && conflict == 1 && unregistered && completed == 0 && !invalidUnregister;
        }
        finally
        {
            _ = RecoveryNative.UnregisterHotKey(0, 1);
            _ = NativeMethods.DestroyWindow(window);
        }
    }

    /// <summary>Verifies that the guard posts one reveal to its still-owned window on an independent request.</summary>
    /// <param name="window">Private desktop window.</param>
    /// <param name="message">Registered reveal message.</param>
    /// <returns>Whether the exact notification arrived once with independent retry still enabled.</returns>
    private static bool ExerciseReveal(nint window, uint message)
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(true);
        var queue = ExerciseQueue();
        var retry = RecoveryGuard.Observe(process.SafeHandle, release, (process.Id, window, message), new(), request);
        return queue && retry && RecoveryNative.PeekMessage(out var posted, window, message, message, 1)
            && posted.Id == message && !RecoveryNative.PeekMessage(out _, window, message, message, 1);
    }

    /// <summary>Checks success and failure marshalling using only a test-owned private-desktop HWND.</summary>
    /// <param name="window">The private test window.</param>
    /// <returns>Whether visibility requests and native error returns were observed.</returns>
    private static bool ExerciseVisibility(nint window)
    {
        var shown = RecoveryNative.ShowWindow(window, RecoveryConstants.ShowWithoutActivation);
        _ = RecoveryNative.PeekMessage(out _, 0, 0, 0, 1);
        var visible = RecoveryNative.IsWindowVisible(window);
        RecoveryNative.HideOwnedWindow(window, Environment.ProcessId);
        _ = RecoveryNative.PeekMessage(out _, 0, 0, 0, 1);
        var hidden = !RecoveryNative.IsWindowVisible(window);
        var invalid = !RecoveryNative.ShowWindow(0, 0);
        return new GuardOperations().Taskbars().Length == 0 && shown && visible && hidden && invalid;
    }

    /// <summary>Exercises native session lookup success and every deterministic session refusal.</summary>
    /// <param name="window">The private test window.</param>
    /// <returns>Whether exact session identity is enforced.</returns>
    private static bool ExerciseSessions(nint window)
    {
        var exact = RecoveryGuard.ValidateOwner(Environment.ProcessId, window);
        var firstFailed = RecoveryGuard.ValidateOwner(Environment.ProcessId, window, static (uint _, out uint session) =>
        {
            session = 0;
            return false;
        });
        var calls = 0;
        var secondFailed = RecoveryGuard.ValidateOwner(Environment.ProcessId, window, (uint _, out uint session) =>
        {
            calls++;
            session = 0;
            return calls == 1;
        });
        calls = 0;
        var mismatch = RecoveryGuard.ValidateOwner(Environment.ProcessId, window, (uint _, out uint session) =>
        {
            calls++;
            session = (uint)calls;
            return true;
        });
        var invalid = RecoveryNative.ProcessIdToSessionId(uint.MaxValue, out _);
        return exact && !firstFailed && !secondFailed && !mismatch && !invalid;
    }

    /// <summary>Posts test messages only to the private guard thread's own queue.</summary>
    /// <returns>Whether irrelevant messages are skipped and the emergency message is recognized.</returns>
    private static bool ExerciseQueue()
    {
        const uint Ordinary = 0x8002;
        _ = RecoveryNative.PeekMessage(out _, 0, 0, 0, 0);
        var thread = NativeMethods.GetCurrentThreadId();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        const int Flood = 64;
        for (var index = 0; index < Flood; index++)
        {
            if (!NativeMethods.PostThreadMessage(thread, Ordinary, 0, 0))
            {
                return false;
            }
        }

        var wake = RecoveryNative.WaitForSignal(process.SafeHandle, release, request, 0);
        var emergency = NativeMethods.PostThreadMessage(thread, RecoveryConstants.HotKeyMessage, 0, 0);
        var prioritized = wake == RecoveryConstants.GuardHandles && emergency && RecoveryGuard.EmergencyRequested()
            && RecoveryNative.WaitForSignal(process.SafeHandle, release, request, 0) == RecoveryConstants.GuardHandles
            && !RecoveryGuard.EmergencyRequested() && !RecoveryGuard.EmergencyRequested();
        return prioritized && ExerciseUrgentMessages(thread)
            && RecoveryNative.WaitForSignal(process.SafeHandle, release, request, 0) == RecoveryConstants.WaitTimeout;
    }

    /// <summary>Exercises urgent messages with no preceding queue traffic.</summary>
    /// <param name="thread">Private thread.</param>
    /// <returns>Whether both requests were consumed immediately.</returns>
    private static bool ExerciseUrgentMessages(uint thread)
    {
        const uint Quit = 0x0012;
        return NativeMethods.PostThreadMessage(thread, RecoveryConstants.HotKeyMessage, 0, 0) && RecoveryGuard.EmergencyRequested()
            && NativeMethods.PostThreadMessage(thread, Quit, 0, 0) && RecoveryGuard.EmergencyRequested();
    }

    /// <summary>Owns the Windows APIs used solely to create and close undisplayed test surfaces.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Creates an owned desktop without activating it.</summary>
        /// <param name="name">Unique test desktop name.</param>
        /// <param name="device">Default display device.</param>
        /// <param name="mode">Default mode.</param>
        /// <param name="flags">Creation flags.</param>
        /// <param name="access">Requested desktop rights.</param>
        /// <param name="security">Default current-user security.</param>
        /// <returns>The owned desktop handle.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "CreateDesktopW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        internal static partial nint CreateDesktop(string name, string? device, nint mode, uint flags, uint access, nint security);

        /// <summary>Closes only the test-owned desktop handle.</summary>
        /// <param name="desktop">Owned desktop handle.</param>
        /// <returns>Whether the desktop handle was closed.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool CloseDesktop(nint desktop);

        /// <summary>Binds only the fresh test thread to its undisplayed desktop.</summary>
        /// <param name="desktop">The test-owned desktop.</param>
        /// <returns>Whether the thread binding succeeded.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SetThreadDesktop(nint desktop);

        /// <summary>Creates a test-owned standard-class popup.</summary>
        /// <param name="extended">Extended styles.</param>
        /// <param name="className">Standard class name.</param>
        /// <param name="title">Empty title.</param>
        /// <param name="style">Popup styles.</param>
        /// <param name="x">Horizontal position.</param>
        /// <param name="y">Vertical position.</param>
        /// <param name="width">Test width.</param>
        /// <param name="height">Test height.</param>
        /// <param name="parent">No parent.</param>
        /// <param name="menu">No menu.</param>
        /// <param name="instance">Default module.</param>
        /// <param name="parameter">No creation data.</param>
        /// <returns>The owned window.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        internal static partial nint CreateWindowEx(uint extended, string className, string title, uint style,
            int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

        /// <summary>Destroys only the test-owned private window.</summary>
        /// <param name="window">The owned test window.</param>
        /// <returns>Whether the private window was destroyed.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DestroyWindow(nint window);

        /// <summary>Reads the fresh test thread identity.</summary>
        /// <returns>The native thread identifier.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static partial uint GetCurrentThreadId();

        /// <summary>Posts only to the private test thread queue.</summary>
        /// <param name="thread">The test thread identifier.</param>
        /// <param name="message">The test message.</param>
        /// <param name="word">The word argument.</param>
        /// <param name="data">The message data.</param>
        /// <returns>Whether the private message was posted.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool PostThreadMessage(uint thread, uint message, nuint word, nint data);
    }
}
