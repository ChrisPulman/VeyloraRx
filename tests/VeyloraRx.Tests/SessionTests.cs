// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Layout;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Runs startup, fault handling and recovery against private window stations.</summary>
public sealed partial class DesktopTests
{
    /// <summary>IPC recovery request.</summary>
    private const string RevealCommand = "reveal";

    /// <summary>Timer notification to the bar.</summary>
    private const uint HealthTick = 0x113;

    /// <summary>Frame rearrangement notification.</summary>
    private const uint ApplyLayout = 0x8006;

    /// <summary>Simulated appbar notification.</summary>
    private const uint AppBarChangedMessage = 0x8003;

    /// <summary>Ensures recovery is armed before reservation, and yields on loss of the guard.</summary>
    /// <returns>The test result.</returns>
    [Test]
    public async Task GuardedSessionTransitions()
    {
        var trace = await SessionTrace(CheckReservation);
        await Assert.That(trace).IsEqualTo("takeover|True|True|True|revealed|0|alongside|True|True|True");
    }

    /// <summary>Runs both real message pumps on a non-interactive desktop.</summary>
    /// <returns>The test result.</returns>
    [Test]
    public async Task StartupModes()
    {
        var trace = await SessionTrace(CheckStartup);
        await Assert.That(trace).IsEqualTo("1|0|0|0|True|True");
    }

    /// <summary>A callback fault during display reconfiguration must unwind into recovery.</summary>
    /// <returns>The test result.</returns>
    [Test]
    public async Task TopologyFaultClosesHost()
    {
        var trace = await SessionTrace(CheckCallbackFailure);
        await Assert.That(trace).IsEqualTo("1|True|True");
    }

    /// <summary>Runs a synchronous test with all native state owned by the new window thread.</summary>
    /// <param name="body">Session scenario.</param>
    /// <returns>Ordered observations from the worker.</returns>
    private static async Task<string> SessionTrace(Func<List<string>> body)
    {
        const int TimeoutSeconds = 30;
        var result = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => RunIsolated(result, body)) { IsBackground = true };
        thread.Start();
        return string.Join('|', await result.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds)));
    }

    /// <summary>Starts with independent storage, endpoint, reservations and Explorer substitute.</summary>
    /// <returns>Startup, shutdown and repair status codes.</returns>
    private static List<string> CheckStartup()
    {
        using var root = new SessionRoot();
        using var probe = new GuardProbe();
        var options = root.Options(probe);
        string[] restore = ["--restore"];
        var trace = new List<string> { Program.Start(restore, options).ToString(System.Globalization.CultureInfo.InvariantCulture) };
        probe.Ready = true;
        trace.Add(Program.Start(restore, options).ToString(System.Globalization.CultureInfo.InvariantCulture));
        PostQuitMessage(0);
        trace.Add(Program.Start(["--safe"], options).ToString(System.Globalization.CultureInfo.InvariantCulture));
        PostQuitMessage(0);
        trace.Add(Program.Start([], options).ToString(System.Globalization.CultureInfo.InvariantCulture));
        trace.Add((probe.Armed > 0).ToString());
        trace.Add((probe.Reserved.Count == 0 && !probe.Hidden).ToString());
        return trace;
    }

    /// <summary>Exercises all negotiated edge transitions without calling the system appbar API.</summary>
    /// <returns>Observed ownership and navigation state.</returns>
    private static List<string> CheckReservation()
    {
        const string Status = "status";
        const string Resume = "resume";
        using var root = new SessionRoot();
        using var probe = new GuardProbe { Ready = true };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        using var host = new Desktop(model, recovery, layout: probe);
        host.Prepare(false);
        var bar = FindWindow(HostClass, HostTitle);
        _ = Call(host, RevealCommand);
        _ = Call(host, Resume);
        var trace = new List<string> { Call(host, Status), (probe.Reserved.Count >= 2 && probe.Hidden).ToString() };
        var before = probe.Moves;
        foreach (var window in probe.Reserved)
        {
            _ = SendMessage(window, AppBarChangedMessage, 0, 0);
            _ = SendMessage(window, AppBarChangedMessage, 1, 0);
        }

        trace.Add((probe.Moves == before + probe.Reserved.Count).ToString());
        ExerciseSessionMessages(host, model, bar);
        model.Save(model.Settings with { DockEdge = "top", BarEdge = "bottom" });
        _ = SendMessage(bar, ApplyLayout, 0, 0);
        model.Save(model.Settings with { DockReserve = false });
        _ = SendMessage(bar, ApplyLayout, 0, 0);
        trace.Add(probe.Reserved.Contains(bar).ToString());
        probe.Ready = false;
        _ = SendMessage(bar, HealthTick, 0, 0);
        trace.Add(Call(host, Status));
        trace.Add(probe.Reserved.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = Call(host, Resume);
        trace.Add(Call(host, Status));
        trace.Add((model.Alerts.Count != 0).ToString());
        probe.Ready = true;
        _ = Call(host, RevealCommand);
        _ = Call(host, Resume);
        var options = root.Options(probe);
        using var instance = new Mutex(false, options.InstanceName);
        _ = Program.Start([], options);
        trace.Add((model.State.Page == ShellPage.Settings).ToString());
        _ = Program.Start(["--restore"], options);
        trace.Add((!probe.Hidden && probe.Reserved.Count == 0).ToString());
        return trace;
    }

    /// <summary>Checks health ticks and application callbacks across focused views.</summary>
    /// <param name="host">Private host.</param>
    /// <param name="model">In-memory state and temporary data.</param>
    /// <param name="bar">Primary bar.</param>
    private static void ExerciseSessionMessages(Desktop host, ShellModel model, nint bar)
    {
        const uint SettingsChange = 0x1A;
        const uint WorkArea = 0x2F;
        const uint WindowsChanged = 0x8004;
        const uint Close = 0x10;
        _ = SendMessage(bar, SettingsChange, WorkArea, 0);
        _ = Call(host, "timer");
        _ = SendMessage(bar, HealthTick, 0, 0);
        model.State.Open(ShellPage.Calendar);
        _ = SendMessage(bar, HealthTick, 0, 0);
        var panel = FindWindow(HostClass, "VeyloraRx  /  Calendar");
        _ = SendMessage(panel, AppBarChangedMessage, 1, 0);
        _ = SendMessage(panel, Close, 0, 0);
        _ = Call(host, "windows");
        _ = SendMessage(bar, WindowsChanged, 0, 0);
        _ = Call(host, "search", "@ abc");
        _ = SendMessage(bar, WindowsChanged, 0, 0);
        _ = Call(host, "search", "abc");
        _ = SendMessage(bar, WindowsChanged, 0, 0);
    }

    /// <summary>Throws from a monitor provider during callback dispatch, never across the native boundary.</summary>
    /// <returns>Exit status and cleanup observations.</returns>
    private static List<string> CheckCallbackFailure()
    {
        using var root = new SessionRoot();
        using var probe = new GuardProbe { Ready = true };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        var unused = new Desktop(model, recovery);
        unused.Dispose();
        unused.Dispose();
        var fail = false;
        DisplayMonitor[] ReadDisplay() => fail ? throw new InvalidOperationException("Display lost") : MonitorTopology.Enumerate();
        var host = new Desktop(model, recovery, layout: probe) { EnumerateDisplays = ReadDisplay };
        int status;
        using (host)
        {
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            _ = Call(host, "resume");
            fail = true;
            _ = PostMessage(FindWindow(HostClass, HostTitle), ApplyLayout, 0, 0);
            status = host.Pump();
        }

        return [status.ToString(System.Globalization.CultureInfo.InvariantCulture), (!probe.Hidden).ToString(), (probe.Reserved.Count == 0).ToString()];
    }

    /// <summary>Isolates all session storage and named OS objects.</summary>
    private sealed class SessionRoot : IDisposable
    {
        /// <summary>Gets the test-owned directory.</summary>
        internal string Path { get; } = Directory.CreateTempSubdirectory("VeyloraRx-session-").FullName;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Directory.Delete(Path, true);

        /// <summary>Creates a private session.</summary>
        /// <param name="probe">Simulated system shell.</param>
        /// <returns>Resources for this run.</returns>
        internal SessionOptions Options(GuardProbe probe) => new()
        {
            InstanceName = $@"Local\VeyloraRx.Tests.{Guid.NewGuid():N}",
            Endpoint = $"VeyloraRx.Tests.{Guid.NewGuid():N}",
            Layout = probe,
            OpenRecovery = () => probe,
            Roaming = Path,
            Local = Path,
            Index = new() { ApplicationRoots = [], FileRoots = [] },
        };
    }

    /// <summary>Simulates session ownership and appbar registration without modifying the active desktop.</summary>
    private sealed class GuardProbe : IRecoveryHost, IAppBarPlatform
    {
        /// <inheritdoc/>
        public bool IsGuardAlive => Ready;

        /// <summary>Gets or sets a value indicating whether recovery can be armed.</summary>
        internal bool Ready { get; set; }

        /// <summary>Gets a value indicating whether the simulated taskbar is hidden.</summary>
        internal bool Hidden { get; private set; }

        /// <summary>Gets the number of guard requests.</summary>
        internal int Armed { get; private set; }

        /// <summary>Gets the number of layout notifications.</summary>
        internal int Moves { get; private set; }

        /// <summary>Gets the current work-area claims.</summary>
        internal HashSet<nint> Reserved { get; } = [];

        /// <summary>Gets or sets a one-shot action before the shell opens its window.</summary>
        internal Action? DuringRestore { get; set; }

        /// <summary>Gets or sets an action during the guard handshake.</summary>
        internal Action? DuringArm { get; set; }

        /// <summary>Gets or sets an action after the simulated taskbar changes.</summary>
        internal Action? DuringHide { get; set; }

        /// <inheritdoc/>
        public bool ArmGuard(nint hostWindow, uint revealMessage)
        {
            Armed++;
            DuringArm?.Invoke();
            return Ready;
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool EnsureExplorer() => Ready;

        /// <inheritdoc/>
        public bool RestoreExplorer()
        {
            var callback = DuringRestore;
            DuringRestore = null;
            callback?.Invoke();
            return Ready;
        }

        /// <inheritdoc/>
        public bool TakeOver()
        {
            Hidden = true;
            DuringHide?.Invoke();
            return true;
        }

        /// <inheritdoc/>
        public void Reveal(nint hostWindow) => Hidden = false;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Register(nint window, uint callbackMessage) => Reserved.Add(window);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public DisplayBounds Reserve(nint window, AppBarEdge edge, DisplayBounds bounds) => bounds;

        /// <inheritdoc/>
        public void Move(nint window, DisplayBounds bounds) => Moves++;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Remove(nint window) => Reserved.Remove(window);

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
