// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using VeyloraRx.Core;
using VeyloraRx.Layout;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises command routing with every external action replaced by an in-memory boundary.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Window row action.</summary>
    private const string RoutingWindowVerb = "window";

    /// <summary>Launch row action.</summary>
    private const string RoutingLaunchVerb = "launch";

    /// <summary>Expected notification page.</summary>
    private const string RoutingNotifications = "Notifications";

    /// <summary>Approved fixture text.</summary>
    private const string RoutingText = "fixture";

    /// <summary>Shelf row action.</summary>
    private const string RoutingShelfVerb = "shelf";

    /// <summary>Control row action.</summary>
    private const string RoutingControlVerb = "control";

    /// <summary>Reveal row action.</summary>
    private const string RoutingRevealVerb = "reveal";

    /// <summary>Checks that command filters preview settings and shortcuts until the user activates a row.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task AccessPreviewAndInvoke()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new RoutingFixture();
            var model = fixture.Model;
            _ = fixture.Host.ProcessRequest(new(1, "preview", WorkerAccess, ["sound-defaultinputproperties"]));
            var trace = new List<string> { model.State.Page.ToString(), model.Rows[0].Title, (fixture.Controls.Count == 0).ToString() };
            fixture.Invoke(model.Rows[0]);
            trace.Add(fixture.Controls[0]);
            model.State.Open(ShellPage.Search);
            model.State.SetQuery(",privacy-downloadsfolder");
            model.Project();
            trace.Add(model.Rows[0].Target);
            model.State.SetQuery("Win +Ctrl+ Enter");
            model.Project();
            foreach (var item in model.Rows)
            {
                if (item.Verb == ShellModel.NativeVerb)
                {
                    trace.Add(item.Target);
                }
            }

            trace.Add((fixture.Controls.Count == 1).ToString());
            return trace;
        });
        await Assert.That(trace).IsEqualTo("Access|Default microphone properties|True|sound-defaultinputproperties|privacy-downloadsfolder|narrator-toggle|True");
    }

    /// <summary>Verifies clipboard, launch, controls, windows and workspace commands through injected boundaries.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task InjectedCommandRouting()
    {
        var run = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => RunIsolated(run, ExerciseRouting)) { IsBackground = true };
        worker.Start();
        const int TimeoutSeconds = 30;
        var trace = await run.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        string[] expected =
        [
            "Search", "Closed", "2", "3", RoutingNotifications, "injected-control", "Closed",
            "activate:20|minimize:10|minimize:20|activate:10", "TaskView|Create|Previous|Next", RoutingNotifications, RoutingNotifications,
            "2", "Injected history", "0", "0", FalseText,
        ];
        await Assert.That(string.Join('|', trace)).IsEqualTo(string.Join('|', expected));
    }

    /// <summary>Verifies synthetic keyboard messages against an injected key-state reader and window system.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task InjectedKeyboardRouting()
    {
        var run = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => RunIsolated(run, ExerciseRoutingKeys)) { IsBackground = true };
        worker.Start();
        const int TimeoutSeconds = 30;
        var trace = await run.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        string[] expected =
        [
            "snap:20:Left|snap:20:Right|snap:20:Maximize|close:20", "1", "0", "0", "0", "0", "0", FalseText,
        ];
        await Assert.That(string.Join('|', trace)).IsEqualTo(string.Join('|', expected));
    }

    /// <summary>Executes actions through the private host without calling external Windows operations.</summary>
    /// <returns>Observable routing results.</returns>
    private static List<string> ExerciseRouting()
    {
        using var fixture = new RoutingFixture();
        var trace = new List<string>();
        TraceInjectedLaunch(fixture, trace);
        TraceInjectedWindows(fixture, trace);
        TraceInjectedClipboard(fixture, trace);
        TraceInjectedFailures(fixture);
        TraceUnknownActionWords(fixture);
        fixture.Invoke(new(string.Empty, "quit", string.Empty));
        trace.Add(fixture.Host.Pump().ToString(CultureInfo.InvariantCulture));
        trace.Add(ShellLaunch.Open(fixture.Bar, Path.Combine(fixture.Root.FullName, "missing-no-ui.exe")).ToString(CultureInfo.InvariantCulture));
        trace.Add(fixture.Platform.Attempted.ToString());
        return trace;
    }

    /// <summary>Verifies successful and rejected file handoffs without opening their targets.</summary>
    /// <param name="fixture">Injected host.</param>
    /// <param name="trace">Observable outcomes.</param>
    private static void TraceInjectedLaunch(RoutingFixture fixture, List<string> trace)
    {
        const string Copy = "copy";
        fixture.CopyAccepted = false;
        fixture.Invoke(new(string.Empty, Copy, RoutingText));
        trace.Add(fixture.Model.State.Page.ToString());
        fixture.CopyAccepted = true;
        fixture.Invoke(new(string.Empty, Copy, RoutingText));
        trace.Add(fixture.Model.State.Page.ToString());
        var file = Path.Combine(fixture.Root.FullName, "fixture.txt");
        File.WriteAllText(file, RoutingText);
        fixture.Invoke(new(string.Empty, RoutingLaunchVerb, file));
        fixture.Invoke(new(string.Empty, RoutingShelfVerb, fixture.Root.FullName));
        trace.Add(fixture.Launches.Count.ToString(CultureInfo.InvariantCulture));
        fixture.Invoke(new(string.Empty, "explorer", string.Empty));
        trace.Add(fixture.Launches.Count.ToString(CultureInfo.InvariantCulture));
        fixture.LaunchAccepted = false;
        fixture.Invoke(new(string.Empty, RoutingLaunchVerb, file));
        trace.Add(fixture.Model.State.Page.ToString());
        fixture.Invoke(new(string.Empty, RoutingControlVerb, "injected-control"));
        trace.Add(fixture.Controls[0]);
        trace.Add(fixture.Model.State.Page.ToString());
    }

    /// <summary>Verifies task and virtual-desktop handoffs against recording boundaries.</summary>
    /// <param name="fixture">Injected host.</param>
    /// <param name="trace">Observable outcomes.</param>
    private static void TraceInjectedWindows(RoutingFixture fixture, List<string> trace)
    {
        fixture.Invoke(new(string.Empty, RoutingWindowVerb, "20"));
        fixture.Invoke(new(string.Empty, RoutingWindowVerb, "999"));
        fixture.Invoke(new(string.Empty, "desktop", string.Empty));
        const int FirstTaskButton = 300;
        const int EmptyTaskButton = 305;
        const int BeyondTaskButton = 399;
        _ = SendMessage(fixture.Bar, CommandMessage, FirstTaskButton, 0);
        _ = SendMessage(fixture.Bar, CommandMessage, EmptyTaskButton, 0);
        _ = SendMessage(fixture.Bar, CommandMessage, BeyondTaskButton, 0);
        trace.Add(string.Join('|', fixture.Windows.Calls));
        const string Workspace = "workspace";
        foreach (var operation in new[] { "overview", "new", "previous", "next" })
        {
            fixture.Invoke(new(string.Empty, Workspace, operation));
        }

        trace.Add(string.Join('|', fixture.Desktops.Calls));
        fixture.Desktops.Accepted = false;
        fixture.Invoke(new(string.Empty, Workspace, "next"));
        trace.Add(fixture.Model.State.Page.ToString());
        fixture.Invoke(new(string.Empty, Workspace, "unknown"));
        trace.Add(fixture.Model.State.Page.ToString());
        fixture.Invoke(new(string.Empty, RoutingRevealVerb, string.Empty));
        _ = Call(fixture.Host, "resume");
    }

    /// <summary>Exercises each decision of generated action-string dispatch without matching an action.</summary>
    /// <param name="fixture">Injected host.</param>
    private static void TraceUnknownActionWords(RoutingFixture fixture)
    {
        string[] actions =
        [
            "workspace", "open", "prefix", ShellModel.EditPlanVerb, ShellModel.ZoneVerb, RoutingRevealVerb, "quit", "plan", "task", "dismiss", "copy", "explorer",
            RoutingLaunchVerb, RoutingShelfVerb, RoutingControlVerb, ShellModel.NativeVerb, ShellModel.ConflictVerb,
            OutputReading.Verb, ShellModel.CacheVerb, ShellModel.RebuildVerb, ShellModel.MoreFiles, ShortcutGuide.BrowserVerb,
            "rescan", "windows-alignment", "windows-search", "autohide", "reserve", RoutingWindowVerb, "desktop", "layout", "screens", "takeover", "history", "clock", "edge", "theme", "reload",
        ];
        foreach (var action in actions)
        {
            for (var index = 0; index < action.Length; index++)
            {
                var chars = action.ToCharArray();
                chars[index] = chars[index] == 'z' ? 'x' : 'z';
                fixture.Invoke(new(string.Empty, new(chars), string.Empty));
            }
        }

        fixture.Invoke(new(string.Empty, RoutingShelfVerb, "relative-path"));
        fixture.Invoke(new(string.Empty, string.Empty, string.Empty));
        fixture.Invoke(new(string.Empty, "x", string.Empty));
        fixture.Invoke(default);
        const int InputControl = 200;
        _ = SendMessage(fixture.Bar, CommandMessage, InputControl, 0);
        _ = SendMessage(fixture.Bar, CommandMessage, ResultsControl, 0);
        const int AfterPages = 13;
        const int BeforeSurfaces = 99;
        const int AfterSurfaces = 108;
        const int BeforeInput = 199;
        const int AfterInput = 202;
        const int BeforeTasks = 299;
        foreach (var id in new[] { 0, AfterPages, BeforeSurfaces, AfterSurfaces, BeforeInput, AfterInput, BeforeTasks, ushort.MaxValue })
        {
            _ = SendMessage(fixture.Bar, CommandMessage, (nuint)id, 0);
        }

        const uint OtherListNotification = 0x300C9;
        _ = SendMessage(fixture.Bar, CommandMessage, OtherListNotification, 0);
    }

    /// <summary>Verifies capture consent and visible history refresh using an in-memory reader.</summary>
    /// <param name="fixture">Injected host.</param>
    /// <param name="trace">Observable outcomes.</param>
    private static void TraceInjectedClipboard(RoutingFixture fixture, List<string> trace)
    {
        const uint ClipboardUpdate = 0x31D;
        fixture.Model.Save(fixture.Model.Settings with { ClipboardHistory = true });
        fixture.Model.State.Open(ShellPage.Clipboard);
        _ = SendMessage(fixture.Bar, ClipboardUpdate, 0, 0);
        var text = fixture.Model.Rows[0].Title;
        fixture.Model.State.Open(ShellPage.Search);
        _ = SendMessage(fixture.Bar, ClipboardUpdate, 0, 0);
        _ = Call(fixture.Host, RoutingRevealVerb);
        _ = SendMessage(fixture.Bar, ClipboardUpdate, 0, 0);
        _ = Call(fixture.Host, "resume");
        fixture.Model.Save(fixture.Model.Settings with { ClipboardHistory = false });
        _ = SendMessage(fixture.Bar, ClipboardUpdate, 0, 0);
        trace.Add(fixture.Reads.ToString(CultureInfo.InvariantCulture));
        trace.Add(text);
    }

    /// <summary>Verifies that every supported exception family becomes a local alert.</summary>
    /// <param name="fixture">Injected host.</param>
    private static void TraceInjectedFailures(RoutingFixture fixture)
    {
        Exception[] failures =
        [
            new Win32Exception(), new IOException(), new ArgumentException(), new UnauthorizedAccessException(),
            new InvalidOperationException(), new JsonException(),
        ];
        foreach (var error in failures)
        {
            fixture.ControlFailure = error;
            fixture.Invoke(new(string.Empty, RoutingControlVerb, "injected-failure"));
        }
    }

    /// <summary>Executes only synthetic key messages addressed to fixture controls.</summary>
    /// <returns>Recorded key routing.</returns>
    private static List<string> ExerciseRoutingKeys()
    {
        using var fixture = new RoutingFixture();
        const int Left = 37;
        const int Right = 39;
        const int Up = 38;
        const int Delete = 46;
        const int Pin = 80;
        const int Letter = 65;
        const int UnassignedKey = 14;
        fixture.ControlPressed = true;
        foreach (var key in new[] { Left, Right, Up })
        {
            fixture.Keys(new(string.Empty, RoutingWindowVerb, "20"), key);
        }

        fixture.ControlPressed = false;
        fixture.Keys(new(string.Empty, RoutingWindowVerb, "20") { Window = fixture.Model.Windows[1] }, Delete);
        fixture.Host.AcceptSelection(0);
        fixture.ControlPressed = true;
        var trace = new List<string> { string.Join('|', fixture.Windows.Calls) };
        var pin = Path.Combine(fixture.Root.FullName, "pin.exe");
        fixture.Keys(new(string.Empty, RoutingLaunchVerb, pin), Pin);
        trace.Add(fixture.Model.Settings.Pins.Length.ToString(CultureInfo.InvariantCulture));
        fixture.Keys(new(string.Empty, RoutingLaunchVerb, pin), Pin);
        trace.Add(fixture.Model.Settings.Pins.Length.ToString(CultureInfo.InvariantCulture));
        _ = fixture.Model.Plans.Execute("+ Delete fixture task");
        fixture.ControlPressed = false;
        fixture.Keys(new(string.Empty, "task", fixture.Model.Plans.Rows[0].Id.ToString("D")), Delete);
        fixture.Host.AcceptSelection(0);
        trace.Add(fixture.Model.Plans.Rows.Count.ToString(CultureInfo.InvariantCulture));
        fixture.ControlPressed = true;
        fixture.Keys(new(string.Empty, RoutingWindowVerb, "999"), Left);
        fixture.ControlPressed = false;
        fixture.Keys(new(string.Empty, RoutingWindowVerb, "999"), Delete);
        fixture.Keys(new(string.Empty, RoutingWindowVerb, "20"), Letter);
        fixture.Keys(new(string.Empty, "none", string.Empty), Up);
        fixture.Keys(new(string.Empty, "none", string.Empty), Delete);
        fixture.Keys(new(string.Empty, "none", string.Empty), Delete, false);
        fixture.ControlPressed = false;
        fixture.Keys(new(string.Empty, "none", string.Empty), UnassignedKey);
        fixture.Keys(new(string.Empty, "none", string.Empty), Up);
        fixture.Keys(new(string.Empty, "none", string.Empty), Letter);
        trace.Add(fixture.Model.Settings.Pins.Length.ToString(CultureInfo.InvariantCulture));
        trace.Add(fixture.Reads.ToString(CultureInfo.InvariantCulture));
        trace.Add(fixture.Controls.Count.ToString(CultureInfo.InvariantCulture));
        trace.Add(fixture.Platform.Attempted.ToString());
        return trace;
    }

    /// <summary>Owns a private session with recording boundaries for every external action.</summary>
    private sealed class RoutingFixture : IDisposable
    {
        /// <summary>Owned recovery transaction.</summary>
        private readonly RecoverySession _recovery;

        /// <summary>Initializes a new instance of the <see cref="RoutingFixture"/> class.</summary>
        internal RoutingFixture()
        {
            Model = new(Root.FullName, Root.FullName);
            _recovery = new(Platform);
            Host = new(Model, _recovery, new WindowCatalog(Windows), new VirtualDesktops(Desktops, Environment.CurrentManagedThreadId))
            {
                KeyState = key => (ControlPressed && key == 0x11) || Modifier == key ? (short)-1 : (short)0,
                WriteClipboard = (_, _) => CopyAccepted,
                ReadClipboard = _ => ReadHistory(),
                ReadCursor = ReadPoint,
                ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
                ExecuteControl = Execute,
                LaunchFile = (_, path) => RecordLaunch(path),
                EnumerateDisplays = Screens,
            };
            Host.Prepare(true);
            Bar = FindWindow(HostClass, HostTitle);
        }

        /// <summary>Gets the fixture directory.</summary>
        internal DirectoryInfo Root { get; } = Directory.CreateTempSubdirectory("VeyloraRx-routing-");

        /// <summary>Gets the session model.</summary>
        internal ShellModel Model { get; }

        /// <summary>Gets the host.</summary>
        internal Desktop Host { get; }

        /// <summary>Gets the private bar handle.</summary>
        internal nint Bar { get; }

        /// <summary>Gets the recording window system.</summary>
        internal RoutingWindows Windows { get; } = new();

        /// <summary>Gets the recording desktop system.</summary>
        internal RoutingDesktops Desktops { get; } = new();

        /// <summary>Gets the recovery boundary.</summary>
        internal NoTakeover Platform { get; } = new();

        /// <summary>Gets recorded launches.</summary>
        internal List<string> Launches { get; } = [];

        /// <summary>Gets recorded control identifiers.</summary>
        internal List<string> Controls { get; } = [];

        /// <summary>Gets or sets whether the injected control key is down.</summary>
        internal bool ControlPressed { get; set; }

        /// <summary>Gets or sets a held modifier for a routing test.</summary>
        internal int Modifier { get; set; }

        /// <summary>Gets or sets the simulated pointer, or null for no interactive pointer.</summary>
        internal long? Cursor { get; set; }

        /// <summary>Gets or sets the simulated clipboard outcome.</summary>
        internal bool CopyAccepted { get; set; }

        /// <summary>Gets or sets the simulated launch outcome.</summary>
        internal bool LaunchAccepted { get; set; } = true;

        /// <summary>Gets or sets a control failure to simulate.</summary>
        internal Exception? ControlFailure { get; set; }

        /// <summary>Gets the number of approved history reads.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            Host.Dispose();
            _recovery.Dispose();
            Model.Dispose();
            Root.Delete(true);
        }

        /// <summary>Invokes one explicitly supplied presenter row.</summary>
        /// <param name="row">Fixture row.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Invoke(in Tile row) => InvokeIsolatedRow(Host, Model, row);

        /// <summary>Runs one key message and consumes its local message-pump exit.</summary>
        /// <param name="row">Fixture row.</param>
        /// <param name="key">Synthetic virtual-key code.</param>
        /// <param name="listFocus">Whether the list, rather than the input, owns focus.</param>
        /// <param name="data">Native repeat and scancode flags.</param>
        internal void Keys(in Tile row, int key, bool listFocus = true, nint data = 0)
        {
            const uint KeyDown = 0x100;
            const uint Close = 0x10;
            _ = Call(Host, "apps");
            var edit = GetFocus();
            var list = GetDlgItem(GetParent(edit), ResultsControl);
            Model.Rows.Clear();
            Model.Rows.Add(row);
            Model.State.Select(0);
            _ = SendMessage(list, SelectRowMessage, 0, 0);
            const uint SelectionChanged = 0x100C9;
            _ = SendMessage(Bar, CommandMessage, SelectionChanged, 0);
            var target = listFocus ? list : edit;
            _ = SetFocus(target);
            _ = PostMessage(target, KeyDown, (nuint)key, data);
            _ = PostMessage(Bar, Close, 0, 0);
            _ = Host.Pump();
        }

        /// <summary>Provides one deterministic display without changing monitor configuration.</summary>
        /// <returns>A fixture snapshot.</returns>
        private static DisplayMonitor[] Screens()
        {
            const int Width = 1600;
            const int Height = 900;
            const int Dpi = 96;
            return [new(1, "Routing fixture", new(0, 0, Width, Height), new(0, 0, Width, Height), Dpi, true)];
        }

        /// <summary>Reads the simulated signed screen point.</summary>
        /// <param name="point">Packed coordinates.</param>
        /// <returns>Nonzero when a cursor is available.</returns>
        private int ReadPoint(out long point)
        {
            point = Cursor.GetValueOrDefault();
            return Cursor.HasValue ? 1 : 0;
        }

        /// <summary>Records a launch and returns its simulated result.</summary>
        /// <param name="path">Validated fixture path.</param>
        /// <returns>Simulated success.</returns>
        private int RecordLaunch(string path)
        {
            Launches.Add(path);
            return LaunchAccepted ? 1 : 0;
        }

        /// <summary>Reads already-approved fixture text without using a clipboard.</summary>
        /// <returns>Whether new text was added.</returns>
        private bool ReadHistory()
        {
            Reads++;
            return Model.History.Add("Injected history");
        }

        /// <summary>Records a control action or throws its configured failure.</summary>
        /// <param name="id">Fixture identifier.</param>
        private void Execute(string id)
        {
            if (ControlFailure is not null)
            {
                throw ControlFailure;
            }

            Controls.Add(id);
        }
    }

    /// <summary>Records window actions and never calls a native API.</summary>
    private sealed class RoutingWindows : IWindowSystem
    {
        /// <summary>First fake handle.</summary>
        private const long FirstHandle = 10;

        /// <summary>Second fake handle.</summary>
        private const long SecondHandle = 20;

        /// <inheritdoc/>
        public long Foreground => 0;

        /// <summary>Gets recorded operations.</summary>
        internal List<string> Calls { get; } = [];

        /// <inheritdoc/>
        public IReadOnlyList<WindowItem> ReadWindows(nint excludedWindow) =>
            [new(FirstHandle, 1, "First fixture", string.Empty, string.Empty, false, false), new(SecondHandle, 1, "Second fixture", string.Empty, string.Empty, false, false)];

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetProcessId(nint window) => 1;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Activate(nint window) => Record($"activate:{window}");

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Minimize(nint window) => Record($"minimize:{window}");

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Close(nint window) => Record($"close:{window}");

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Snap(nint window, SnapPosition position) => Record($"snap:{window}:{position}");

        /// <summary>Records an operation.</summary>
        /// <param name="text">Operation description.</param>
        /// <returns>Simulated success.</returns>
        private bool Record(string text)
        {
            Calls.Add(text);
            return true;
        }
    }

    /// <summary>Records virtual-desktop handoffs without inserting keyboard input.</summary>
    private sealed class RoutingDesktops : IVirtualDesktopPlatform
    {
        /// <summary>Gets requested shortcuts.</summary>
        internal List<DesktopShortcut> Calls { get; } = [];

        /// <summary>Gets or sets the simulated handoff result.</summary>
        internal bool Accepted { get; set; } = true;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsKnownCurrent(nint window) => Accepted;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsCurrent(nint window) => true;

        /// <inheritdoc/>
        public bool SendShortcut(DesktopShortcut shortcut)
        {
            Calls.Add(shortcut);
            return Accepted;
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Follow(nint shellWindow, nint foreground) => true;

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
