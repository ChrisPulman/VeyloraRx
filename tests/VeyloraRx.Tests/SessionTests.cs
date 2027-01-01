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

    /// <summary>IPC explicit retry request.</summary>
    private const string ResumeCommand = "resume";

    /// <summary>IPC mode query.</summary>
    private const string StatusCommand = "status";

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
        await Assert.That(trace).IsEqualTo("takeover|True|True|True|revealed|0|revealed|True|True|True");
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

    /// <summary>Checks interruption at each claim boundary stops further appbar registrations.</summary>
    /// <param name="boundary">Platform operation that interrupts ownership.</param>
    /// <param name="reconfigure">Whether to interrupt a running display reconfiguration.</param>
    /// <param name="interruption">Guard loss, event request, or native Reveal notification.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("hide", false, 0)]
    [Arguments("hide", false, 1)]
    [Arguments("lease", false, 0)]
    [Arguments("lease", false, 1)]
    [Arguments("register", false, 0)]
    [Arguments("register", false, 1)]
    [Arguments("register", false, 2)]
    [Arguments("reserve", false, 0)]
    [Arguments("reserve", false, 1)]
    [Arguments("reserve", false, 2)]
    [Arguments("move", false, 0)]
    [Arguments("move", false, 1)]
    [Arguments("release", true, 0)]
    [Arguments("release", true, 1)]
    [Arguments("display", true, 0)]
    [Arguments("display", true, 1)]
    [Arguments("register", true, 0)]
    [Arguments("register", true, 1)]
    [Arguments("register", true, 2)]
    [Arguments("reserve", true, 0)]
    [Arguments("reserve", true, 1)]
    [Arguments("reserve", true, 2)]
    [Arguments("move", true, 0)]
    [Arguments("move", true, 1)]
    public async Task ReservationInterruptionRevealsWindows(string boundary, bool reconfigure, int interruption)
    {
        var trace = await SessionTrace(() => InterruptReservation(boundary, reconfigure, interruption));
        await Assert.That(trace).IsEqualTo("True|revealed|True|True|True|takeover|True");
    }

    /// <summary>Releases all claims when ownership changes during an appbar callback.</summary>
    /// <param name="requestReveal">Whether to request Reveal instead of losing the guard.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AppBarCallbackChecksOwnership(bool requestReveal)
    {
        var trace = await SessionTrace(() =>
        {
            using var root = new SessionRoot();
            using var request = new ManualResetEvent(false);
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var host = new Desktop(model, recovery, layout: probe) { RevealRequest = request };
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            _ = Call(host, ResumeCommand);
            var registered = probe.Registered;
            probe.DuringReserve = () =>
            {
                if (requestReveal)
                {
                    _ = request.Set();
                }
                else
                {
                    probe.Ready = false;
                }
            };
            _ = SendMessage(host.Bar, AppBarChangedMessage, 1, 0);
            return
            [
                Call(host, StatusCommand),
                (!probe.Hidden && probe.Reserved.Count == 0 && probe.Registered == registered).ToString(),
                (IsWindowVisible(host.ResumeWindow) != 0 && IsWindowVisible(host.Bar) == 0).ToString(),
            ];
        });
        await Assert.That(trace).IsEqualTo("revealed|True|True");
    }

    /// <summary>Returns native access before a reservation failure leaves the native callback.</summary>
    /// <param name="failureAt">Claim whose negotiation throws.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task ReservationFailureReleasesPriorClaims(int failureAt)
    {
        const int ResumeCommandId = 101;
        var trace = await SessionTrace(() =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var host = new Desktop(model, recovery, layout: probe);
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            probe.DuringReserve = () =>
            {
                if (probe.Registered == failureAt)
                {
                    throw new InvalidOperationException("Reservation failed");
                }
            };
            _ = SendMessage(host.ResumeWindow, 0x111, ResumeCommandId, 0);
            var nativeAccess = !probe.Hidden && probe.Reserved.Count == 0;
            return [host.Pump().ToString(System.Globalization.CultureInfo.InvariantCulture), nativeAccess.ToString()];
        });
        await Assert.That(trace).IsEqualTo("1|True");
    }

    /// <summary>Injects ownership loss without touching the interactive desktop or system appbars.</summary>
    /// <param name="boundary">Operation where ownership changes.</param>
    /// <param name="reconfigure">Whether initial takeover precedes the interruption.</param>
    /// <param name="interruption">Guard loss, event, or native message.</param>
    /// <returns>Claim count, recovery visibility, and retry observations.</returns>
    private static List<string> InterruptReservation(string boundary, bool reconfigure, int interruption)
    {
        using var root = new SessionRoot();
        using var request = new ManualResetEvent(false);
        using var probe = new GuardProbe { Ready = true };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        var interrupted = false;
        var inject = false;
        Desktop? host = null;
        void Interrupt()
        {
            if (!inject || interrupted)
            {
                return;
            }

            interrupted = true;
            InterruptOwnership(probe, request, host!, interruption);
        }

        using var desktop = new Desktop(model, recovery, layout: probe) { RevealRequest = request, EnumerateDisplays = () => ReadInterruptedDisplays(boundary, Interrupt) };
        host = desktop;
        host.Prepare(false);
        _ = Call(host, RevealCommand);
        if (reconfigure)
        {
            _ = Call(host, ResumeCommand);
        }

        var before = probe.Registered;
        SetInterruption(probe, boundary, Interrupt);
        inject = true;
        if (reconfigure)
        {
            _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        }
        else
        {
            _ = Call(host, ResumeCommand);
        }

        var expected = boundary is "register" or "reserve" or "move" ? 1 : 0;
        var trace = new List<string>
        {
            (interrupted && probe.Registered - before == expected).ToString(),
            Call(host, StatusCommand),
            (!probe.Hidden && probe.Reserved.Count == 0).ToString(),
            (IsWindowVisible(host.ResumeWindow) != 0).ToString(),
            (IsWindowVisible(host.Bar) == 0).ToString(),
        };
        probe.Ready = true;
        _ = Call(host, ResumeCommand);
        trace.Add(Call(host, StatusCommand));
        trace.Add((probe.Hidden && probe.Reserved.Count >= 2 && IsWindowVisible(host.ResumeWindow) == 0).ToString());
        return trace;
    }

    /// <summary>Injects recovery between releasing old claims and acquiring new ones.</summary>
    /// <param name="boundary">Selected interruption boundary.</param>
    /// <param name="interrupt">One-shot recovery request.</param>
    /// <returns>The private desktop topology.</returns>
    private static DisplayMonitor[] ReadInterruptedDisplays(string boundary, Action interrupt)
    {
        if (boundary == "display")
        {
            interrupt();
        }

        return MonitorTopology.Enumerate();
    }

    /// <summary>Changes the simulated ownership at a selected platform boundary.</summary>
    /// <param name="probe">Simulated shell and watchdog.</param>
    /// <param name="request">Independent recovery signal.</param>
    /// <param name="host">Host receiving native notifications.</param>
    /// <param name="interruption">Guard loss, event, or message.</param>
    private static void InterruptOwnership(GuardProbe probe, ManualResetEvent request, Desktop host, int interruption)
    {
        if (interruption == 0)
        {
            probe.Ready = false;
        }
        else if (interruption == 1)
        {
            _ = request.Set();
        }
        else
        {
            _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
        }
    }

    /// <summary>Installs the interruption on one appbar or recovery operation.</summary>
    /// <param name="probe">Platform receiving the callback.</param>
    /// <param name="boundary">Selected operation.</param>
    /// <param name="interrupt">One-shot interruption.</param>
    private static void SetInterruption(GuardProbe probe, string boundary, Action interrupt)
    {
        switch (boundary)
        {
            case "hide":
            {
                probe.DuringHide = interrupt;
                break;
            }

            case "lease":
            {
                probe.AfterLeaseRead = interrupt;
                break;
            }

            case "register":
            {
                probe.DuringRegister = interrupt;
                break;
            }

            case "reserve":
            {
                probe.DuringReserve = interrupt;
                break;
            }

            case "move":
            {
                probe.DuringMove = interrupt;
                break;
            }

            case "release":
            {
                probe.DuringRemove = interrupt;
                break;
            }
        }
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
        const string Status = StatusCommand;
        const string Resume = ResumeCommand;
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
        model.State.SetQuery("+ test tomorrow 09:00 tz:");
        _ = SendMessage(bar, HealthTick, 0, 0);
        model.State.SetQuery(string.Empty);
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
            _ = Call(host, ResumeCommand);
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

        /// <inheritdoc/>
        public bool HasGuardLease
        {
            get
            {
                var observed = Ready;
                AfterLeaseRead?.Invoke();
                return observed;
            }
        }

        /// <summary>Gets or sets a simulated ownership change after the guard probe.</summary>
        internal Action? AfterLeaseRead { get; set; }

        /// <summary>Gets or sets a value indicating whether recovery can be armed.</summary>
        internal bool Ready { get; set; }

        /// <summary>Gets a value indicating whether the simulated taskbar is hidden.</summary>
        internal bool Hidden { get; private set; }

        /// <summary>Gets the number of guard requests.</summary>
        internal int Armed { get; private set; }

        /// <summary>Gets the number of layout notifications.</summary>
        internal int Moves { get; private set; }

        /// <summary>Gets the cumulative number of registration attempts.</summary>
        internal int Registered { get; private set; }

        /// <summary>Gets the current work-area claims.</summary>
        internal HashSet<nint> Reserved { get; } = [];

        /// <summary>Gets or sets a one-shot action before the shell opens its window.</summary>
        internal Action? DuringRestore { get; set; }

        /// <summary>Gets or sets an action during the guard handshake.</summary>
        internal Action? DuringArm { get; set; }

        /// <summary>Gets or sets an action after the simulated taskbar changes.</summary>
        internal Action? DuringHide { get; set; }

        /// <summary>Gets or sets an action after appbar registration.</summary>
        internal Action? DuringRegister { get; set; }

        /// <summary>Gets or sets a shell adjustment to the requested reservation.</summary>
        internal Func<AppBarEdge, DisplayBounds, DisplayBounds>? Grant { get; set; }

        /// <summary>Gets or sets an action during work-area negotiation.</summary>
        internal Action? DuringReserve { get; set; }

        /// <summary>Gets or sets an action after an appbar move.</summary>
        internal Action? DuringMove { get; set; }

        /// <summary>Gets or sets an action after an existing claim is released.</summary>
        internal Action? DuringRemove { get; set; }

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
        public void Register(nint window, uint callbackMessage)
        {
            _ = Reserved.Add(window);
            Registered++;
            DuringRegister?.Invoke();
        }

        /// <inheritdoc/>
        public DisplayBounds Reserve(nint window, AppBarEdge edge, DisplayBounds bounds)
        {
            DuringReserve?.Invoke();
            return Grant?.Invoke(edge, bounds) ?? bounds;
        }

        /// <inheritdoc/>
        public void Move(nint window, DisplayBounds bounds)
        {
            Moves++;
            DuringMove?.Invoke();
        }

        /// <inheritdoc/>
        public void Remove(nint window)
        {
            _ = Reserved.Remove(window);
            DuringRemove?.Invoke();
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
