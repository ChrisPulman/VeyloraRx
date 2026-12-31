// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises real Win32 surfaces on a private, never activated desktop.</summary>
[NotInParallel]
public sealed partial class DesktopTests
{
    /// <summary>Expected unsupported token.</summary>
    private const string UnsupportedText = "unsupported";

    /// <summary>Expected theme token.</summary>
    private const string ThemeText = "theme";

    /// <summary>Expected notify token.</summary>
    private const string NotifyText = "notify";

    /// <summary>Expected timer token.</summary>
    private const string TimerText = "timer";

    /// <summary>Expected False token.</summary>
    private const string FalseText = "False";

    /// <summary>Expected True token.</summary>
    private const string TrueText = "True";

    /// <summary>Verifies navigation, IPC, drawing, commands and recovery without taking over Windows.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task IsolatedSurfaces()
    {
        var run = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => RunIsolated(run)) { IsBackground = true };
        worker.Start();
        const int TimeoutSeconds = 30;
        var trace = await run.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        string[] expected =
        [
            "alongside", "unsupported_revision", UnsupportedText, UnsupportedText, "failed", UnsupportedText,
            "Search", "Windows", "Settings", "Controls", "Power", "Notifications", "Plans", "Pins",
            ThemeText, "Dark", NotifyText, TimerText, "todo", "event", "3", "search", "Copy result    12",
            "Settings", TrueText, TrueText, FalseText, TrueText, TrueText, FalseText, TrueText,
            "reveal", "revealed", "resume", "alongside", "stop", FalseText,
            "0", "Plans", "Check input", TrueText, "0", "Closed", "0",
        ];
        await Assert.That(string.Join('|', trace)).IsEqualTo(string.Join('|', expected));
    }

    /// <summary>Starts a dedicated thread before allocating windows, hooks or a message queue.</summary>
    /// <param name="result">The outcome to return to TUnit.</param>
    /// <param name="exercise">Optional isolated scenario.</param>
    /// <exception cref="Win32Exception">Desktop creation failed.</exception>
    private static void RunIsolated(TaskCompletionSource<List<string>> result, Func<List<string>>? exercise = null)
    {
        try
        {
            const uint CreateMenu = 0x0004;
            const uint DesktopAccess = 0x0083 | CreateMenu;
            var original = NativeMethods.GetThreadDesktop(NativeMethods.GetCurrentThreadId());
            using var desktop = NativeMethods.CreateDesktop($"VeyloraRx-{Guid.NewGuid():N}", 0, 0, 0, DesktopAccess, 0);
            if (desktop.IsInvalid || NativeMethods.SetThreadDesktop(desktop) == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                result.SetResult(exercise is null ? Exercise() : exercise());
            }
            finally
            {
                _ = NativeMethods.RestoreDesktop(original);
            }
        }
        catch (Exception error)
        {
            _ = result.TrySetException(error);
        }
    }

    /// <summary>Composes a real host with a recovery platform incapable of altering the system shell.</summary>
    /// <returns>The observable command outcomes.</returns>
    private static List<string> Exercise()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-isolated-");
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            var platform = new NoTakeover();
            using var recovery = new RecoverySession(platform);
            using var host = new Desktop(model, recovery);
            host.Prepare(true);
            var trace = new List<string>();
            TraceRequests(host, model, trace);
            TraceInput(model, trace);
            foreach (var action in new[] { "reveal", "status", "resume", "diagnose", "stop" })
            {
                trace.Add(Call(host, action));
            }

            trace.Add(platform.Attempted.ToString());
            TraceKeyboard(host, model, trace);
            return trace;
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Routes valid and rejected requests on the owning UI thread.</summary>
    /// <param name="host">The isolated host.</param>
    /// <param name="model">The model under test.</param>
    /// <param name="trace">The result sequence.</param>
    private static void TraceRequests(Desktop host, ShellModel model, List<string> trace)
    {
        const int Oversize = 1025;
        trace.Add(Call(host, "status"));
        trace.Add(host.ProcessRequest(new(1, "revision", ThemeText, [], 1)).Error!.Code);
        trace.Add(Call(host, "missing"));
        trace.Add(Call(host, "unknown", "text"));
        trace.Add(Call(host, ThemeText, "unknown"));
        trace.Add(Call(host, NotifyText, new string('x', Oversize)));
        foreach (var action in new[] { "apps", "switch", "settings", "controls", "power", "notifications", TimerText, "dock" })
        {
            trace.Add(Call(host, action));
        }

        trace.Add(Call(host, ThemeText, "Dark"));
        trace.Add(Call(host, ThemeText));
        trace.Add(Call(host, NotifyText, "Example"));
        trace.Add(Call(host, TimerText, "1", "Rest"));
        trace.Add(Call(host, "todo", "Coffee"));
        trace.Add(Call(host, "event", "Meet", "tomorrow", "10:00"));
        trace.Add(model.Plans.Rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        trace.Add(Call(host, "search", "=3*4"));
        trace.Add(model.Rows[0].Title);
    }

    /// <summary>Sends notifications only to controls on the private desktop.</summary>
    /// <param name="model">The current session.</param>
    /// <param name="trace">The result sequence.</param>
    private static void TraceInput(ShellModel model, List<string> trace)
    {
        const uint Command = 0x111;
        const uint Timer = 0x113;
        const uint HotKey = 0x312;
        const uint ListDoubleClick = 0x200C9;
        var bar = FindWindow("Static", "VeyloraRx Desktop");
        _ = SendMessage(bar, Desktop.OpenSettings, 0, 0);
        trace.Add(model.State.Page.ToString());
        _ = SendMessage(bar, Command, ListDoubleClick, 0);
        trace.Add((!model.Settings.Takeover).ToString());
        model.State.Select(1);
        _ = SendMessage(bar, Command, ListDoubleClick, 0);
        trace.Add((!model.Settings.ShowClock).ToString());
        trace.Add(model.Settings.ClipboardHistory.ToString());
        _ = SendMessage(bar, Command, (nuint)ShellPage.Plans, 0);
        _ = SendMessage(bar, Timer, 1, 0);
        _ = SendMessage(bar, Command, ListDoubleClick, 0);
        trace.Add(model.Plans.Rows[0].IsPaused.ToString());
        _ = SendMessage(bar, Command, ListDoubleClick, 0);
        trace.Add((!model.Plans.Rows[0].IsPaused).ToString());
        trace.Add(model.Plans.Rows[1].IsCompleted.ToString());
        _ = SendMessage(bar, HotKey, 0, 0);
        trace.Add((model.State.Page == ShellPage.Search).ToString());
    }

    /// <summary>Drives keyboard input through the real STA pump using only the private desktop.</summary>
    /// <param name="host">Test host.</param>
    /// <param name="model">Observed session state.</param>
    /// <param name="trace">Observed event order.</param>
    private static void TraceKeyboard(Desktop host, ShellModel model, List<string> trace)
    {
        const uint Key = 0x100;
        const int Enter = 13;
        const int Escape = 27;
        const int Down = 40;
        const int Up = 38;
        const uint Close = 0x10;
        const int Last = 3;
        var bar = FindWindow("Static", "VeyloraRx Desktop");
        _ = Call(host, "run", "+ Check input");
        var edit = GetFocus();
        _ = PostMessage(edit, Key, Enter, 0);
        _ = PostMessage(edit, Key, Down, 0);
        _ = PostMessage(edit, Key, Up, 0);
        _ = PostMessage(bar, Close, 0, 0);
        trace.Add(host.Pump().ToString(System.Globalization.CultureInfo.InvariantCulture));
        trace.Add(model.State.Page.ToString());
        trace.Add(model.Plans.Rows[Last].Title);
        model.State.Select(Last);
        _ = PostMessage(edit, Key, Enter, 0);
        _ = PostMessage(edit, Key, Escape, 0);
        _ = PostMessage(bar, Close, 0, 0);
        var exit = host.Pump();
        trace.Add(model.Plans.Rows[Last].IsCompleted.ToString());
        trace.Add(exit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        trace.Add(model.State.Page.ToString());
        trace.Add(model.State.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Returns an operation result or a typed error code.</summary>
    /// <param name="host">The UI thread host.</param>
    /// <param name="topic">The command.</param>
    /// <param name="options">Command arguments.</param>
    /// <returns>The observed response.</returns>
    private static string Call(Desktop host, string topic, params string[] options)
    {
        var response = host.ProcessRequest(new(1, "request", topic, options));
        return response.Result ?? response.Error!.Code;
    }

    /// <summary>Private desktop management functions.</summary>
    private static partial class NativeMethods
    {
        [LibraryImport("user32.dll", EntryPoint = "CreateDesktopW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial PrivateDesktop CreateDesktop(string name, nint device, nint mode, uint flags, uint access, nint attributes);

        [LibraryImport("user32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int SetThreadDesktop(PrivateDesktop desktop);

        /// <summary>Returns to the original desktop.</summary>
        /// <param name="desktop">Original desktop.</param>
        /// <returns>Nonzero for success.</returns>
        [LibraryImport("user32.dll", EntryPoint = "SetThreadDesktop")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int RestoreDesktop(nint desktop);

        /// <summary>Calls the Windows int CloseDesktop function.</summary>
        /// <param name="desktop">The desktop.</param>
        /// <returns>The Windows result.</returns>
        [LibraryImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int CloseDesktop(nint desktop);

        /// <summary>Calls the Windows nint GetThreadDesktop function.</summary>
        /// <param name="thread">The thread.</param>
        /// <returns>The Windows result.</returns>
        [LibraryImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GetThreadDesktop(uint thread);

        /// <summary>Identifies the isolated thread.</summary>
        /// <returns>Its identifier.</returns>
        [LibraryImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial uint GetCurrentThreadId();
    }

    /// <summary>Owns the test desktop handle.</summary>
    private sealed class PrivateDesktop : SafeHandleZeroOrMinusOneIsInvalid
    {
        /// <summary>Initializes a new instance of the <see cref="PrivateDesktop"/> class.</summary>
        public PrivateDesktop()
            : base(true)
        {
        }

        /// <inheritdoc/>
        protected override bool ReleaseHandle() => NativeMethods.CloseDesktop(handle) != 0;
    }

    /// <summary>Records attempts to arm recovery or take over other windows.</summary>
    private sealed class NoTakeover : IRecoveryPlatform
    {
        /// <inheritdoc/>
        public bool IsGuardAlive => false;

        /// <summary>Gets whether the host tried to alter the system desktop.</summary>
        internal bool Attempted { get; private set; }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool EnsureExplorer() => true;

        /// <inheritdoc/>
        public bool ArmGuard(nint hostWindow, uint revealMessage) => Attempted = true;

        /// <inheritdoc/>
        public bool TakeOver() => Attempted = true;

        /// <inheritdoc/>
        public void Reveal(nint hostWindow)
        {
        }
    }
}
