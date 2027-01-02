// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Recovery/VeyloraRx.Recovery.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VeyloraRx.Recovery;
using VeyloraRx.Tools;

// A separate Native AOT harness. Every window, keyboard and shell mutation is simulated.
// The parent/child process handles, guard protocol, watchdog and journal are real.
var error = Console.Error;

if (RuntimeFeature.IsDynamicCodeSupported)
{
    error.WriteLine("Publish the recovery probe with Native AOT before running it.");
    return 0x2;
}

if (args is ["--shell-failure"])
{
    return 1;
}

var retain = args is ["--retain-fixtures"];

if (args.Length != 0 && !retain)
{
    var id = Guid.ParseExact(Environment.GetEnvironmentVariable("VEYLORARX_PROBE_ID")!, "N");
    using var child = new ProbeRecovery(id, Environment.GetEnvironmentVariable("VEYLORARX_PROBE_MODE")!, false);
    return args is ["--owner"] ? child.RunOwner() : child.RunGuard(args);
}

foreach (var fault in new[]
{
    ProbeRecovery.DuringArm, ProbeRecovery.DuringValidation, ProbeRecovery.DuringHide, ProbeRecovery.Emergency, ProbeRecovery.QueuedQuit, ProbeRecovery.Retry, ProbeRecovery.Fallback,
    ProbeRecovery.Partial, ProbeRecovery.ExitOwner, ProbeRecovery.LateShow, ProbeRecovery.MissingJournal, ProbeRecovery.GuardExit,
    ProbeRecovery.GuardDuringHide, ProbeRecovery.GuardWithoutJournal, ProbeRecovery.WorkerShow, ProbeRecovery.WorkerPrimary, ProbeRecovery.Replacement, ProbeRecovery.GuardReplacement,
    ProbeRecovery.DelayedPrimary, ProbeRecovery.LateShell, ProbeRecovery.EarlyExit, ProbeRecovery.UnreadableExit,
    ProbeRecovery.LockedShell, ProbeRecovery.AfterReplay, ProbeRecovery.LivePrimary, ProbeRecovery.StaleGuard,
    ProbeRecovery.HotkeyShow, ProbeRecovery.RequestShow, ProbeRecovery.WaitFailure, ProbeRecovery.ReleaseShow,
    "restore", "stalled", ProbeRecovery.StalledShow, ProbeRecovery.LostWindow,
    ProbeRecovery.BeforePrimary, ProbeRecovery.BeforeSecondary,
    ProbeRecovery.ExitBoth, ProbeRecovery.ColdPrimary, ProbeRecovery.ColdRetry, ProbeRecovery.DamagedPrimary, ProbeRecovery.DamagedMirror,
})
{
    using var scenario = new ProbeRecovery(Guid.NewGuid(), fault, true, retain);
    if (scenario.Measure(Console.Out))
    {
        continue;
    }

    error.WriteLine($"Failed recovery scenario {fault}");
    return 1;
}

return 0;

namespace VeyloraRx.Tools
{
    /// <summary>Isolated visibility and crash simulation shared by three copies of the probe.</summary>
    internal sealed partial class ProbeRecovery : IRecoveryJournalPlatform, IDisposable
    {
        /// <summary>Reveals before the guard can acknowledge readiness.</summary>
        internal const string DuringArm = "reveal-during-arm";

        /// <summary>Signals Reveal when the owner verifies a taskbar after committing intent.</summary>
        internal const string DuringValidation = "reveal-during-validation";

        /// <summary>Signals the session request inside the first simulated taskbar hide.</summary>
        internal const string DuringHide = "reveal-during-hide";

        /// <summary>Requests emergency recovery while UI notification fails.</summary>
        internal const string Emergency = "emergency";

        /// <summary>Guard shutdown behind ordinary posts with a responsive owner.</summary>
        internal const string QueuedQuit = "queued-quit";

        /// <summary>Emergency hotkey after both bars hide and the UI refuses notification.</summary>
        internal const string HotkeyShow = "hotkey-late-show";

        /// <summary>Independent repair with an accepted notification but no UI processing.</summary>
        internal const string RequestShow = "request-late-show";

        /// <summary>Inject the owner release signal in the guard without allowing owner-side replay.</summary>
        internal const string ReleaseShow = "release-late-show";

        /// <summary>A failed wait leaves the guard responsible for the committed changes.</summary>
        internal const string WaitFailure = "wait-failure-late-show";

        /// <summary>Rejects the first attempt to show a surface.</summary>
        internal const string Retry = "retry-show";

        /// <summary>Reject both journal attempts until the independent snapshot has restored visibility.</summary>
        internal const string Fallback = "snapshot-fallback";

        /// <summary>Identifies the partial-hide fixture state.</summary>
        internal const string Partial = "partial-hide";

        /// <summary>Identifies the owner-exit fixture state.</summary>
        internal const string ExitOwner = "owner-exit";

        /// <summary>The guard survives a parent crash and a failed emergency show.</summary>
        internal const string LateShow = "late-show";

        /// <summary>A stalled UI survives both failed attempts and emergency fallback.</summary>
        internal const string StalledShow = "stalled-late-show";

        /// <summary>The host loses its window while its process remains alive.</summary>
        internal const string LostWindow = "lost-host-window";

        /// <summary>Removes the journal after verified mutation and exits the host.</summary>
        internal const string MissingJournal = "owner-exit-lost-journal";

        /// <summary>Exit while the owner cannot check health.</summary>
        internal const string GuardExit = "guard-exit";

        /// <summary>Lose the guard before the first completion marker.</summary>
        internal const string GuardDuringHide = "guard-exit-mid-hide";

        /// <summary>Lose the guard after losing the on-disk journal.</summary>
        internal const string GuardWithoutJournal = "guard-exit-lost-journal";

        /// <summary>The guard exits before a replacement primary is available and the UI withholds health ticks.</summary>
        internal const string WorkerPrimary = "guard-exit-delayed-primary";

        /// <summary>Exits the guard while the secondary taskbar rejects normal replay and fallback.</summary>
        internal const string WorkerShow = "guard-exit-delayed-show";

        /// <summary>Reuse a taskbar handle while both peers are alive.</summary>
        internal const string Replacement = "secondary-replacement";

        /// <summary>Replace a taskbar while the owner cannot perform a health check.</summary>
        internal const string GuardReplacement = "guard-replacement";

        /// <summary>Both old handles disappear before the replacement primary becomes usable.</summary>
        internal const string DelayedPrimary = "delayed-primary";

        /// <summary>The shell exits after the first unsuccessful primary taskbar probe.</summary>
        internal const string LateShell = "late-shell";

        /// <summary>The first simulated Explorer launcher exits before creating a shell window.</summary>
        internal const string EarlyExit = "early-shell-exit";

        /// <summary>Two failed exit observations overlap a successful shell handoff.</summary>
        internal const string UnreadableExit = "unreadable-shell-exit";

        /// <summary>Windows rejects the first Explorer launch with a sharing violation.</summary>
        internal const string LockedShell = "locked-shell";

        /// <summary>Explorer disappears after replay and two starts fail before creating a process.</summary>
        internal const string AfterReplay = "shell-after-replay";

        /// <summary>The old guard resumes inside the next owner's taskbar mutation.</summary>
        internal const string StaleGuard = "stale-guard";

        /// <summary>Both peers die and the first independent show fails.</summary>
        internal const string ColdRetry = "cold-retry-show";

        /// <summary>The guard times out while the owner remains alive for a second repair.</summary>
        internal const string LivePrimary = "live-primary";

        /// <summary>Both peers exit before Explorer supplies a visible replacement primary.</summary>
        internal const string ColdPrimary = "cold-primary";

        /// <summary>Damage the first record after both processes die.</summary>
        internal const string DamagedPrimary = "cold-damaged-primary";

        /// <summary>Truncate the mirror after both processes die.</summary>
        internal const string DamagedMirror = "cold-damaged-mirror";

        /// <summary>Identifies the both-exit fixture state.</summary>
        internal const string ExitBoth = "both-exit";

        /// <summary>Lose both peers after committing intent but before changing the first surface.</summary>
        internal const string BeforePrimary = "both-exit-before-primary";

        /// <summary>Lose both peers after completing the first hide but before changing the second surface.</summary>
        internal const string BeforeSecondary = "both-exit-before-secondary";

        /// <summary>Window message delivered only to the probe guard's own thread.</summary>
        private const uint HotKey = 0x0312;

        /// <summary>Private posted-message queue mask.</summary>
        private const uint PostedMessages = 0x0008;

        /// <summary>Identifies the visible fixture state.</summary>
        private const string Visible = "visible";

        /// <summary>Identifies the hidden fixture state.</summary>
        private const string Hidden = "hidden";

        /// <summary>Second visible taskbar.</summary>
        private const int Secondary = 2;

        /// <summary>Taskbar hidden before startup.</summary>
        private const int Untouched = 3;

        /// <summary>Bounds each cross-process wait in milliseconds.</summary>
        private const int Timeout = 15_000;

        /// <summary>Includes the guard's full backoff after the five-second primary visibility deadline.</summary>
        private const int PrimaryReplayTimeout = 25_000;

        /// <summary>Distinctive code for an intentional abrupt exit.</summary>
        private const int AbruptExit = 23;

        /// <summary>Simulated reveal message.</summary>
        private const uint Reveal = 0x8001;

        /// <summary>Unique fixture and event identity.</summary>
        private readonly Guid _id;

        /// <summary>Selected process fault.</summary>
        private readonly string _fault;

        /// <summary>Private temporary directory.</summary>
        private readonly string _root;

        /// <summary>Recovery journal location.</summary>
        private readonly string _path;

        /// <summary>Production transaction log.</summary>
        private readonly RecoveryJournal _journal;

        /// <summary>Indicates ownership of the fixture directory.</summary>
        private readonly bool _coordinator;

        /// <summary>Whether the caller requested preservation of the private fixture files.</summary>
        private readonly bool _retain;

        /// <summary>Observed by the blocked owner only after the exit worker has finished replay.</summary>
        private readonly ManualResetEvent _withdrawn = new(false);

        /// <summary>Indicates the owner has entered the fault phase.</summary>
        private readonly EventWaitHandle _hidden;

        /// <summary>Signals guard cleanup or intentional loss.</summary>
        private readonly EventWaitHandle _guardDone;

        /// <summary>Indicates that the guard saw the shell without its primary taskbar.</summary>
        private readonly EventWaitHandle _polled;

        /// <summary>Releases the replacement primary after the first failed probe.</summary>
        private readonly EventWaitHandle _primary;

        /// <summary>Real process lifetime checks.</summary>
        private readonly WindowsRecoveryJournalPlatform _identity = new();

        /// <summary>Independent process handle for observing the actual guard exit without firing the host event inline.</summary>
        private Process? _guard;

        /// <summary>Set by the surviving host worker after hidden-strip cleanup.</summary>
        private volatile bool _reservationsRemoved;

        /// <summary>Initializes a new instance of the <see cref="ProbeRecovery"/> class.</summary>
        /// <param name="id">Fixture ID.</param>
        /// <param name="fault">Fault type.</param>
        /// <param name="coordinator">Whether this process owns the temporary directory.</param>
        /// <param name="retain">Keep the coordinator's temporary fixture directory after verification.</param>
        internal ProbeRecovery(Guid id, string fault, bool coordinator, bool retain = false)
        {
            _id = id;
            _fault = fault;
            _coordinator = coordinator;
            _retain = retain;
            _root = Path.Combine(Path.GetTempPath(), $"VeyloraRx-Probe-{id:N}");
            _path = Path.Combine(_root, "intent");
            if (coordinator)
            {
                _ = Directory.CreateDirectory(_root);
                File.WriteAllText(Surface(1), Visible);
                File.WriteAllText(Surface(Secondary), Visible);
                File.WriteAllText(Surface(Untouched), Hidden);
            }

            _journal = new(_path);
            _hidden = new(false, EventResetMode.ManualReset, $@"Local\VeyloraRx.Probe.{id:N}.hidden");
            _polled = new(false, EventResetMode.ManualReset, $@"Local\VeyloraRx.Probe.{id:N}.polled");
            _primary = new(false, EventResetMode.ManualReset, $@"Local\VeyloraRx.Probe.{id:N}.primary");
            _guardDone = new(false, EventResetMode.ManualReset, $@"Local\VeyloraRx.Probe.{id:N}.done");
        }

        /// <inheritdoc/>
        public int SessionId => _identity.SessionId;

        /// <summary>Gets a value indicating whether both peers must exit before independent repair.</summary>
        private bool Orphan => _fault is BeforePrimary or BeforeSecondary or ExitBoth or ColdPrimary or ColdRetry or DamagedPrimary or DamagedMirror;

        /// <summary>Gets whether the fixture exits the guard process at the hide signal.</summary>
        private bool AbruptGuard => _fault is GuardExit or GuardDuringHide or GuardWithoutJournal or WorkerShow or WorkerPrimary;

        /// <summary>Gets a value indicating whether replacement requires a shell launch.</summary>
        private bool RestartShell => _fault is LateShell or EarlyExit or UnreadableExit or LockedShell;

        /// <summary>Gets whether both normal replay and emergency fallback must fail first.</summary>
        private bool DelayedShow => _fault is WorkerShow or LateShow or StalledShow or LostWindow or HotkeyShow or RequestShow or WaitFailure or ReleaseShow;

        /// <summary>Gets the evidence of a refused restore.</summary>
        private string RetryMarker => Path.Combine(_root, Retry);

        /// <summary>Gets a value indicating whether the original Explorer surfaces disappear.</summary>
        private bool ReplacesPrimary => RestartShell || _fault is DelayedPrimary or LivePrimary or ColdPrimary or WorkerPrimary;

        /// <summary>Gets the expected owner exit code for this fault.</summary>
        private int ExpectedCode => Orphan || _fault == Partial || ExitAfterHide ? AbruptExit : 0;

        /// <summary>Gets whether to interrupt the host as soon as both taskbars are hidden.</summary>
        private bool ExitAfterHide => _fault is ExitOwner or LateShow or MissingJournal or StaleGuard or AfterReplay;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsAlive(RecoveryOwner owner) => _identity.IsAlive(owner);

        /// <inheritdoc/>
        public bool Matches(RecoveryWindowIdentity window)
        {
            if (_fault == DuringValidation && _guard is not null && File.Exists(_path))
            {
                _ = _hidden.Set();
            }

            return window.Handle is 1 or Secondary && window.Explorer.SessionId == SessionId && !IsGone(window);
        }

        /// <inheritdoc/>
        public bool IsGone(RecoveryWindowIdentity window) =>
            (ReplacesPrimary || (_fault is Replacement or GuardReplacement && window.Handle == Secondary)) && _hidden.WaitOne(0);

        /// <inheritdoc/>
        public bool SetVisible(RecoveryWindowIdentity window, bool visible)
        {
            if (!Matches(window) || !HasIntent(visible))
            {
                return false;
            }

            if (!visible)
            {
                ValidateHide(window.Handle);
                if (InterruptBeforeHide(window.Handle))
                {
                    return InterruptPeers();
                }
            }

            if (RejectUntilFallback(window, visible))
            {
                return false;
            }

            if (RejectFirstShow(window, visible))
            {
                File.WriteAllText(RetryMarker, Hidden);
                return false;
            }

            File.WriteAllText(Surface(window.Handle), visible ? Visible : Hidden);
            return visible || AfterHide(window.Handle);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _hidden.Dispose();
            _polled.Dispose();
            _primary.Dispose();
            _guardDone.Dispose();
            _guard?.Dispose();
            _withdrawn.Dispose();
            if (_coordinator && !_retain)
            {
                Directory.Delete(_root, true);
            }
        }

        /// <summary>Runs one case and measures the time through observed completion.</summary>
        /// <param name="output">Destination for the timing and verification record.</param>
        /// <returns>Whether all postconditions held.</returns>
        internal bool Measure(TextWriter output)
        {
            output.WriteLine($"Starting {_fault}");
            if (_retain)
            {
                output.WriteLine($"{_fault} fixture={_root}");
            }

            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            start.ArgumentList.Add("--owner");
            start.Environment["VEYLORARX_PROBE_ID"] = _id.ToString("N");
            start.Environment["VEYLORARX_PROBE_MODE"] = _fault;
            using var owner = Process.Start(start)!;
            if (!_hidden.WaitOne(Timeout))
            {
                return false;
            }

            var begin = Stopwatch.GetTimestamp();
            using var repair = Platform();
            if (_fault is "restore" or RequestShow && !repair.RestoreExplorer())
            {
                return false;
            }

            if (!WaitForPeers(owner))
            {
                return false;
            }

            if (Orphan && !RepairOrphan(repair))
            {
                return false;
            }

            // Validate performs a second independent repair. Require guard success before that call.
            if (!GuardShellReady())
            {
                return false;
            }

            var elapsed = Stopwatch.GetElapsedTime(begin);
            var code = owner.WaitForExitStatus().ExitCode;
            var success = Validate(code, repair);
            output.WriteLine($"{_fault} {elapsed.TotalMilliseconds:F2} ms  owner={code}  recovered={success}");
            return success;
        }

        /// <summary>Starts guarded takeover with a simulated desktop.</summary>
        /// <returns>Process status.</returns>
        internal int RunOwner()
        {
            using var platform = Platform();
            using var session = new RecoverySession(platform);
            if (_fault is DuringArm or DuringValidation or DuringHide)
            {
                return session.Begin(1, Reveal, _hidden) ? 1 : 0;
            }

            if (_fault == GuardDuringHide)
            {
                return !session.Begin(1, Reveal) && ObservedGuardExit() && !File.Exists(_path) ? 0 : 1;
            }

            return session.Begin(1, Reveal) ? ObserveOwner(platform, session) : 1;
        }

        /// <summary>Runs the production watchdog against the real owner process.</summary>
        /// <param name="arguments">Standard guard invocation.</param>
        /// <returns>Guard exit status.</returns>
        internal int RunGuard(string[] arguments)
        {
            var trigger = StartTrigger();
            var operations = new GuardOperations
            {
                Journal = _journal,
                JournalPlatform = this,
                Native = Native(),
                ValidateOwner = (_, window) => window == 1 && (_fault != LostWindow || !_hidden.WaitOne(0)),
                RegisterHotKey = static (_, _, _, _) => true,
                UnregisterHotKey = static (_, _) => true,
                Taskbars = Snapshot,
                WaitForSignal = _fault switch
                {
                    StaleGuard => WaitForReplacement,
                    ReleaseShow => (parent, release, request, timeout) =>
                    {
                        if (!_hidden.WaitOne(Timeout))
                        {
                            throw new TimeoutException("No takeover before release.");
                        }

                        _ = release.Set();
                        return new GuardOperations().WaitForSignal(parent, release, request, timeout);
                    },
                    WaitFailure => (_, _, _, _) => _hidden.WaitOne(Timeout) ? uint.MaxValue : throw new TimeoutException("No guarded mutation."),
                    _ => new GuardOperations().WaitForSignal,
                },
                Responds = _ => _fault is not ("stalled" or StalledShow),
                PostMessage = (_, _, _, _) => _fault == LostWindow ? throw new InvalidOperationException("Notification to a reassigned window.") : _fault == RequestShow,
                HideHost = static (_, _) => { },
                HostWithdrawn = static (_, _) => true,
                ReleaseAppBars = static (_, _) => { },
            };
            var status = RecoveryGuard.Run(int.Parse(arguments[1], CultureInfo.InvariantCulture), 1, Reveal, arguments[4], operations);
            _ = trigger?.Unregister(null);
            if (GuardFinished(status))
            {
                _ = _guardDone.Set();
            }

            return status;
        }

        /// <summary>Checks the exit signal expected by the fixture coordinator.</summary>
        /// <param name="status">Guard result.</param>
        /// <returns>Whether this scenario reached its expected guard outcome.</returns>
        private bool GuardFinished(int status) =>
            status == 0 || _fault switch
            {
                WaitFailure => status == 1 && CheckIndependentRetry() == 0,
                LivePrimary => status == 1 && _polled.WaitOne(0) && File.Exists(_path),
                StaleGuard => status == 1 && _primary.WaitOne(0),
                Fallback => File.Exists(RetryMarker) && File.Exists(_path),
                _ => false,
            };

        /// <summary>Checks the boundary between durable intent and a native visibility change.</summary>
        /// <param name="handle">The target surface.</param>
        /// <returns>Whether to interrupt both peers here.</returns>
        private bool InterruptBeforeHide(long handle) =>
            (_fault == BeforePrimary && handle == 1) || (_fault == BeforeSecondary && handle == Secondary);

        /// <summary>Checks that the host never continues after a revoked handshake.</summary>
        /// <param name="handle">The pending mutation.</param>
        /// <exception cref="InvalidOperationException">The host mutated a revoked transaction.</exception>
        private void ValidateHide(long handle)
        {
            if (_fault is DuringArm or DuringValidation)
            {
                throw new InvalidOperationException("A pending reveal must prevent the first mutation.");
            }

            if (_fault is GuardDuringHide or DuringHide && handle == Secondary)
            {
                throw new InvalidOperationException("Revocation must prevent a second hide.");
            }
        }

        /// <summary>Injects faults before the completion marker is written.</summary>
        /// <param name="handle">The just-hidden fixture.</param>
        /// <returns>Whether the mutation succeeded.</returns>
        private bool AfterHide(long handle)
        {
            if (_fault == StaleGuard && _coordinator)
            {
                _ = _primary.Set();
                return _guardDone.WaitOne(Timeout) && File.ReadAllText(Surface(handle)) == Hidden;
            }

            if (_fault == DuringHide)
            {
                return _hidden.Set();
            }

            if (_fault == GuardDuringHide)
            {
                _ = _hidden.Set();
                return ObservedGuardExit();
            }

            if (Orphan && handle == Secondary)
            {
                return InterruptPeers();
            }

            if (_fault == Partial)
            {
                // Die in the mutation, before Hide can flush its completion marker.
                _ = _hidden.Set();
                Environment.Exit(AbruptExit);
            }

            return true;
        }

        /// <summary>Hold the journal mutex until both peers are gone so no peer can retire the intent.</summary>
        /// <returns>False if the guard did not exit with the injected fault.</returns>
        private bool InterruptPeers()
        {
            _ = _hidden.Set();
            if (ObservedGuardExit())
            {
                Environment.Exit(AbruptExit);
            }

            return false;
        }

        /// <summary>Blocks the owner after activation to let the surviving peer recover.</summary>
        /// <param name="platform">The host's recovery adapter.</param>
        /// <param name="session">The current takeover.</param>
        /// <returns>The observed exit result.</returns>
        private int ObserveOwner(WindowsRecoveryPlatform platform, RecoverySession session)
        {
            if (_fault == LivePrimary)
            {
                return CheckLivePrimary(platform, session);
            }

            if (_fault == DelayedPrimary || RestartShell)
            {
                return CheckDelayedPrimary(platform);
            }

            if (_fault is Replacement or GuardReplacement)
            {
                return CheckReplacement(session, platform);
            }

            if (_fault is MissingJournal or GuardWithoutJournal)
            {
                File.Move(_path, $"{_path}.lost");
            }

            _ = _hidden.Set();
            if (ExitAfterHide)
            {
                Environment.Exit(AbruptExit);
            }

            return AwaitRecovery(platform, session);
        }

        /// <summary>Holds back the replacement until guard timeout and host worker withdrawal.</summary>
        /// <param name="platform">The surviving host.</param>
        /// <param name="session">The UI session withholding health ticks.</param>
        /// <returns>The fixture exit code.</returns>
        private int CheckLivePrimary(WindowsRecoveryPlatform platform, RecoverySession session)
        {
            _ = _hidden.Set();
            if (!_guardDone.WaitOne(PrimaryReplayTimeout) || !_withdrawn.WaitOne(Timeout) || !_guard!.WaitForExit(Timeout)
                || _guard.WaitForExitStatus().ExitCode != 1 || !File.Exists(_path))
            {
                return 1;
            }

            _ = _primary.Set();
            return !session.CheckHealth() && Validate(0, platform) ? 0 : 1;
        }

        /// <summary>Offers a new primary only after the guard observes a shell without a taskbar.</summary>
        /// <param name="platform">The owner recovery adapter.</param>
        /// <returns>Zero when the guard completed after the replacement became available.</returns>
        private int CheckDelayedPrimary(WindowsRecoveryPlatform platform)
        {
            _ = _hidden.Set();
            if (RestartShell)
            {
                return _guardDone.WaitOne(Timeout) && Validate(0, platform) ? 0 : 1;
            }

            if (!_polled.WaitOne(Timeout) || _guardDone.WaitOne(0) || !File.Exists(_path))
            {
                return 1;
            }

            _ = _primary.Set();
            return _guardDone.WaitOne(Timeout) && Validate(0, platform) ? 0 : 1;
        }

        /// <summary>Checks recovery after the guard has signalled completion.</summary>
        /// <param name="platform">The owner recovery adapter.</param>
        /// <param name="session">The active transaction.</param>
        /// <returns>The owner exit code.</returns>
        private int AwaitRecovery(WindowsRecoveryPlatform platform, RecoverySession session)
        {
            if (!_guardDone.WaitOne(Timeout))
            {
                return 1;
            }

            if (_fault == WorkerShow)
            {
                return CheckWorkerShow();
            }

            if (DelayedShow)
            {
                return CheckIndependentRetry();
            }

            if (_fault == WorkerPrimary)
            {
                return CheckWorkerPrimary(platform);
            }

            if (_fault is GuardExit or GuardWithoutJournal)
            {
                // No UI polling or disposal is allowed to contribute to this result.
                return WorkerReplayed(platform) ? 0 : 1;
            }

            return SpinWait.SpinUntil(() => !session.CheckHealth(), Timeout) ? 0 : 1;
        }

        /// <summary>Waits for the exit worker alone to restore a delayed secondary.</summary>
        /// <returns>Zero after journal retirement and visibility verification.</returns>
        private int CheckWorkerShow() =>
            ObservedGuardExit() && _withdrawn.WaitOne(Timeout) && SpinWait.SpinUntil(() => !File.Exists(_path), Timeout)
                ? CheckIndependentRetry()
                : 1;

        /// <summary>Requires the guard to finish repair before the UI checks health or disposes.</summary>
        /// <returns>Zero when delayed replay finished.</returns>
        private int CheckIndependentRetry() => !File.Exists(_path) && ExpectedSurfaces() && RetryObserved() ? 0 : 1;

        /// <summary>Waits for independent worker recovery without running a host health check.</summary>
        /// <param name="platform">Simulated shell surfaces.</param>
        /// <returns>The owner exit status.</returns>
        private int CheckWorkerPrimary(WindowsRecoveryPlatform platform)
        {
            if (!ObservedGuardExit() || !_withdrawn.WaitOne(Timeout) || !_polled.WaitOne(Timeout) || !File.Exists(_path))
            {
                return 1;
            }

            _ = _primary.Set();
            return SpinWait.SpinUntil(() => !File.Exists(_path), Timeout) && Validate(0, platform) ? 0 : 1;
        }

        /// <summary>Replaces the secondary surface without stopping the guard.</summary>
        /// <param name="session">The active desktop transaction.</param>
        /// <param name="platform">The owner recovery adapter.</param>
        /// <returns>Zero if the selected peer yielded ownership.</returns>
        private int CheckReplacement(RecoverySession session, WindowsRecoveryPlatform platform)
        {
            File.WriteAllText(Surface(Secondary), Replacement);
            _ = _hidden.Set();
            if (_fault == GuardReplacement)
            {
                return _guardDone.WaitOne(Timeout) && Validate(0, platform) ? 0 : 1;
            }

            return session.HasGuardLease && !session.CheckHealth() ? 0 : 1;
        }

        /// <summary>Checks the release worker's postconditions before running any health check.</summary>
        /// <param name="platform">The host's recovery adapter.</param>
        /// <returns>Whether the guard exited and the worker replayed the transaction.</returns>
        private bool WorkerReplayed(WindowsRecoveryPlatform platform) =>
            _withdrawn.WaitOne(Timeout) && ObservedGuardExit() && SpinWait.SpinUntil(() => _reservationsRemoved, Timeout) && Validate(0, platform);

        /// <summary>Releases the old guard only when the replacement holds the journal mutex.</summary>
        /// <param name="parent">Original process handle.</param>
        /// <param name="release">Original guard release event.</param>
        /// <param name="request">Emergency request event.</param>
        /// <param name="timeout">Normal polling timeout.</param>
        /// <returns>The native wait result after the old owner has exited.</returns>
        /// <exception cref="TimeoutException">The replacement failed to reach the hide boundary.</exception>
        private uint WaitForReplacement(Microsoft.Win32.SafeHandles.SafeProcessHandle parent, EventWaitHandle release, EventWaitHandle request, uint timeout)
        {
            if (!_primary.WaitOne(Timeout))
            {
                throw new TimeoutException("The replacement did not reach the mutation.");
            }

            return new GuardOperations().WaitForSignal(parent, release, request, timeout);
        }

        /// <summary>Reproduces cold repair and a replacement takeover while an old guard is still alive.</summary>
        /// <param name="owner">Original host process.</param>
        /// <returns>Whether both peers and any replacement completed in the expected order.</returns>
        private bool WaitForPeers(Process owner)
        {
            if (!owner.WaitForExit(_fault == LivePrimary ? PrimaryReplayTimeout : Timeout))
            {
                return false;
            }

            if (_fault != StaleGuard)
            {
                return _guardDone.WaitOne(Timeout);
            }

            var replacement = WindowsRecoveryJournalPlatform.CurrentOwner;
            var primary = new RecoveryWindowIdentity(1, new(1, 1, SessionId), false);
            return _journal.Recover(this) && ExpectedSurfaces()
                && _journal.Prepare(replacement, [primary]) && _journal.Hide(replacement, primary, this)
                && _journal.RestoreOwned(this, replacement);
        }

        /// <summary>Checks visibility, replay and the exit code.</summary>
        /// <param name="code">Observed status.</param>
        /// <param name="repair">Independent repair host.</param>
        /// <returns>Whether the probe passed.</returns>
        private bool Validate(int? code, WindowsRecoveryPlatform repair) =>
            code == ExpectedCode && RetryObserved() && RestoredState() && repair.RestoreExplorer() && RestoredState();

        /// <summary>Checks the durable result before and after a second independent repair.</summary>
        /// <returns>Whether the journal retired and visibility remains correct.</returns>
        private bool RestoredState() =>
            !File.Exists(_path) && ExpectedSurfaces() && File.ReadAllText(Surface(Untouched)) == Hidden;

        /// <summary>Checks the exact interrupted state before any independent repair can affect it.</summary>
        /// <returns>Whether the original intent and expected surfaces survived the crash.</returns>
        private bool InterruptedState()
        {
            var primary = _fault == BeforePrimary ? Visible : Hidden;
            var secondary = _fault is BeforePrimary or BeforeSecondary ? Visible : Hidden;
            return File.Exists(_path) && File.ReadAllText(Surface(1)) == primary && File.ReadAllText(Surface(Secondary)) == secondary;
        }

        /// <summary>Checks cold repair through a full missing-primary deadline and another independent request.</summary>
        /// <param name="repair">Coordinator repair entry point.</param>
        /// <returns>Whether cold recovery retired the original intent at the correct time.</returns>
        private bool RepairOrphan(WindowsRecoveryPlatform repair)
        {
            if (!InterruptedState())
            {
                return false;
            }

            if (_fault is DamagedPrimary or DamagedMirror)
            {
                return RepairDamaged(repair);
            }

            if (_fault == ColdPrimary)
            {
                if (repair.RestoreExplorer() || !_polled.WaitOne(0) || !File.Exists(_path))
                {
                    return false;
                }

                _ = _primary.Set();
            }

            return repair.RestoreExplorer();
        }

        /// <summary>Tests independent replay without a surviving guard mapping.</summary>
        /// <param name="repair">Coordinator recovery adapter.</param>
        /// <returns>Whether the exact damaged journal was retained after successful replay.</returns>
        private bool RepairDamaged(WindowsRecoveryPlatform repair)
        {
            const int RecordSize = 4096;
            var bytes = File.ReadAllBytes(_path);
            if (_fault == DamagedPrimary)
            {
                bytes.AsSpan(0, RecordSize).Clear();
            }
            else
            {
                bytes = bytes[..RecordSize];
            }

            File.WriteAllBytes(_path, bytes);
            if (!repair.RestoreExplorer())
            {
                return false;
            }

            var evidence = Directory.GetFiles(_root, $"{Path.GetFileName(_path)}.damaged.*");
            return evidence.Length == 1 && File.ReadAllBytes(evidence[0]).AsSpan().SequenceEqual(bytes);
        }

        /// <summary>Ensures stale handles remain untouched when the replacement primary appears.</summary>
        /// <returns>Whether all simulated surfaces have the expected visibility.</returns>
        private bool ExpectedSurfaces() => ReplacesPrimary
            ? _primary.WaitOne(0) && File.ReadAllText(Surface(1)) == Hidden && File.ReadAllText(Surface(Secondary)) == Hidden
            : File.ReadAllText(Surface(1)) == Visible && File.ReadAllText(Surface(Secondary)) == (_fault is Replacement or GuardReplacement ? Replacement : Visible);

        /// <summary>Simulates a shell whose taskbar appears only after an unsuccessful check.</summary>
        /// <returns>Whether the current primary is visible.</returns>
        private bool PrimaryVisible()
        {
            if (!ReplacesPrimary || _primary.WaitOne(0))
            {
                return true;
            }

            _ = _polled.Set();
            return false;
        }

        /// <summary>Builds a recovery host isolated from Explorer.</summary>
        /// <returns>Probe host.</returns>
        private WindowsRecoveryPlatform Platform() => new(_journal, this, Native());

        /// <summary>Replaces the native shell boundary.</summary>
        /// <returns>Simulated native operations.</returns>
        private RecoveryNativeOperations Native() => new()
        {
            ShellWindow = ShellWindow,
            PrimaryVisible = PrimaryVisible,
            Capture = h => new(h, new(1, 1, SessionId), h == Secondary),
            StartProcess = StartProbeProcess,
            WaitForExit = ObserveExit,
            HideHost = _ => _withdrawn.Set(),
            HostWithdrawn = static (_, _) => true,
            RemoveReservations = (window, process) => _reservationsRemoved = window == 1 && process == Environment.ProcessId,
            RestoreTaskbars = FallbackShow,
        };

        /// <summary>Checks shell handoff evidence before the coordinator can attempt independent repair.</summary>
        /// <returns>Whether the required guard launches have completed.</returns>
        private bool GuardShellReady() => _fault switch
        {
            AfterReplay => _primary.WaitOne(0) && File.ReadAllText(RetryMarker) == "LLS",
            UnreadableExit => _primary.WaitOne(0) && File.ReadAllText(RetryMarker) == "LWW",
            _ => true,
        };

        /// <summary>Simulates a successful handoff while the shell launcher cannot be queried.</summary>
        /// <param name="process">Simulated launcher or actual guard process.</param>
        /// <param name="milliseconds">Requested wait duration.</param>
        /// <returns>The real wait outcome for other process handles.</returns>
        /// <exception cref="System.ComponentModel.Win32Exception">Access denied to the simulated launcher.</exception>
        private bool ObserveExit(Process process, int milliseconds)
        {
            const int Denied = 5;
            if (_fault != UnreadableExit || process.Id != Environment.ProcessId || milliseconds != 0)
            {
                return process.WaitForExit(milliseconds);
            }

            File.AppendAllText(RetryMarker, "W");
            if (File.ReadAllText(RetryMarker) == "LWW")
            {
                _ = _primary.Set();
            }

            throw new System.ComponentModel.Win32Exception(Denied);
        }

        /// <summary>Removes the simulated shell only after the requested fault boundary.</summary>
        /// <returns>A nonzero handle when the shell is available.</returns>
        private nint ShellWindow()
        {
            var missing = _fault == AfterReplay ? _hidden.WaitOne(0) && !File.Exists(_path) : RestartShell && _polled.WaitOne(0);
            return missing && !_primary.WaitOne(0) ? 0 : 1;
        }

        /// <summary>Locates the simulated taskbar state.</summary>
        /// <param name="handle">Simulated taskbar handle.</param>
        /// <returns>Fixture path.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private string Surface(long handle) => Path.Combine(_root, $"bar-{handle}");

        /// <summary>Only the probe itself may be started. A shell launch advances the simulated replacement.</summary>
        /// <param name="start">The requested guard or Explorer invocation.</param>
        /// <returns>The host's guard process or no handle for a simulated launch.</returns>
        /// <exception cref="InvalidOperationException">The guard requested an unexpected shell launch.</exception>
        private Process? StartProbeProcess(ProcessStartInfo start)
        {
            if (!string.Equals(start.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            {
                var shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                if (_fault == AfterReplay)
                {
                    return StartAfterReplay(start.FileName == shell);
                }

                if (!RestartShell || start.FileName != shell || !_polled.WaitOne(0) || _primary.WaitOne(0) || !File.Exists(_path))
                {
                    throw new InvalidOperationException("Unexpected shell launch.");
                }

                return LaunchReplacement();
            }

            var process = Process.Start(start)!;
            _guard = Process.GetProcessById(process.Id);
            _ = _guard.SafeHandle;
            return process;
        }

        /// <summary>Simulates the requested shell launch after verifying its path and journal state.</summary>
        /// <returns>A process handle for scenarios that observe launcher lifetime.</returns>
        private Process? LaunchReplacement()
        {
            if (_fault == UnreadableExit)
            {
                File.AppendAllText(RetryMarker, "L");
                return Process.GetCurrentProcess();
            }

            CheckLaunchLock();
            if (_fault == EarlyExit && !File.Exists(RetryMarker))
            {
                var failed = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--shell-failure") { UseShellExecute = false });
                File.WriteAllText(RetryMarker, Hidden);
                return failed;
            }

            _ = _primary.Set();
            return null;
        }

        /// <summary>Refuses two starts after journal retirement and records the successful handoff.</summary>
        /// <param name="validPath">Whether the process targets the Windows shell.</param>
        /// <returns>No process handle for a simulated shell.</returns>
        /// <exception cref="InvalidOperationException">The requested launch violates the recovery sequence.</exception>
        /// <exception cref="System.ComponentModel.Win32Exception">A simulated file lock.</exception>
        private Process? StartAfterReplay(bool validPath)
        {
            if (!validPath || _primary.WaitOne(0) || File.Exists(_path))
            {
                throw new InvalidOperationException("Unexpected launch after replay.");
            }

            const int LockViolation = 33;
            if (!File.Exists(RetryMarker) || File.ReadAllText(RetryMarker) != "LL")
            {
                File.AppendAllText(RetryMarker, "L");
                throw new System.ComponentModel.Win32Exception(LockViolation);
            }

            File.AppendAllText(RetryMarker, "S");
            _ = _primary.Set();
            return null;
        }

        /// <summary>Injects one transient launch failure before Windows returns a process handle.</summary>
        /// <exception cref="System.ComponentModel.Win32Exception">The simulated shell executable is busy.</exception>
        private void CheckLaunchLock()
        {
            if (_fault != LockedShell || File.Exists(RetryMarker))
            {
                return;
            }

            const int SharingViolation = 32;
            File.WriteAllText(RetryMarker, Hidden);
            throw new System.ComponentModel.Win32Exception(SharingViolation);
        }

        /// <summary>Observes the child process rather than relying on the pre-exit phase marker.</summary>
        /// <returns>Whether the guard exited with the injected code.</returns>
        private bool ObservedGuardExit() => _guard!.WaitForExit(Timeout) && _guard.WaitForExitStatus().ExitCode == AbruptExit;

        /// <summary>Delivers a private queue message or abrupt guard exit after the fixture changes visibility.</summary>
        /// <returns>The test-only trigger, or null for faults outside the guard.</returns>
        private RegisteredWaitHandle? StartTrigger()
        {
            if (!Orphan && !AbruptGuard && _fault is not (Emergency or QueuedQuit or HotkeyShow or Retry or Fallback))
            {
                return null;
            }

            _ = NativeMethods.GetQueueStatus(PostedMessages);
            var thread = NativeMethods.GetCurrentThreadId();
            return ThreadPool.RegisterWaitForSingleObject(_hidden, (_, _) => TriggerFault(thread), null, System.Threading.Timeout.Infinite, true);
        }

        /// <summary>Sends a simulated emergency message only to this guard or exits the current fixture process.</summary>
        /// <param name="thread">The private guard thread.</param>
        private void TriggerFault(uint thread)
        {
            if (_fault is Emergency or QueuedQuit or HotkeyShow or Retry or Fallback)
            {
                if (!PostUrgent(thread))
                {
                    Environment.Exit(1);
                }

                return;
            }

            _ = _guardDone.Set();
            Environment.Exit(AbruptExit);
        }

        /// <summary>Posts optional queue traffic followed by the requested recovery signal.</summary>
        /// <param name="thread">The private guard thread.</param>
        /// <returns>Whether all fixture messages were posted.</returns>
        private bool PostUrgent(uint thread)
        {
            const int Traffic = 64;
            const uint Ordinary = 0x8002;
            const uint Quit = 0x0012;
            if (_fault is QueuedQuit or HotkeyShow)
            {
                for (var index = 0; index < Traffic; index++)
                {
                    if (!NativeMethods.PostThreadMessage(thread, Ordinary, 0, 0))
                    {
                        return false;
                    }
                }
            }

            return NativeMethods.PostThreadMessage(thread, _fault == QueuedQuit ? Quit : HotKey, 1, 0);
        }

        /// <summary>Requires a durable record before hiding and permits recovery after deliberate journal loss.</summary>
        /// <param name="visible">Whether the guard is restoring the original surface.</param>
        /// <returns>Whether the operation has a valid fixture intent.</returns>
        private bool HasIntent(bool visible) => File.Exists(_path) || (visible && _fault is MissingJournal or GuardWithoutJournal);

        /// <summary>Checks whether a restore failure must be injected.</summary>
        /// <param name="window">Simulated surface identity.</param>
        /// <param name="visible">Requested state.</param>
        /// <returns>True only on the first attempt to show the secondary surface.</returns>
        private bool RejectFirstShow(in RecoveryWindowIdentity window, bool visible) =>
            visible && _fault is Retry or ColdRetry && window.Handle == Secondary && !File.Exists(RetryMarker);

        /// <summary>Verifies that retry injection ran when requested.</summary>
        /// <returns>Whether the fault was exercised.</returns>
        private bool RetryObserved() => (!DelayedShow && _fault is not (Retry or Fallback or ColdRetry or EarlyExit or LockedShell)) || File.Exists(RetryMarker);

        /// <summary>Forces both visibility retries to fail before emergency repair.</summary>
        /// <param name="window">The simulated taskbar.</param>
        /// <param name="visible">Requested visibility.</param>
        /// <returns>Whether the independent snapshot is still required.</returns>
        private bool RejectUntilFallback(in RecoveryWindowIdentity window, bool visible) =>
            visible && (_fault == Fallback || DelayedShow) && window.Handle == Secondary && !File.Exists(RetryMarker);

        /// <summary>Marks a successful emergency show without removing the outstanding transaction.</summary>
        /// <param name="handles">A verified originally visible surface.</param>
        /// <returns>Whether the fallback was expected.</returns>
        private bool FallbackShow(nint[] handles)
        {
            if (_fault == StaleGuard)
            {
                File.WriteAllText(Surface(handles[0]), Visible);
                return true;
            }

            if (DelayedShow && handles[0] == Secondary)
            {
                File.WriteAllText(RetryMarker, Hidden);
                return false;
            }

            if (_fault != Fallback || handles.Length != 1 || !File.Exists(_path))
            {
                return false;
            }

            File.WriteAllText(Surface(handles[0]), Visible);
            if (handles[0] == Secondary)
            {
                File.WriteAllText(RetryMarker, Visible);
            }

            return true;
        }

        /// <summary>Simulates a concurrent launch before the guard publishes its snapshot.</summary>
        /// <returns>The two visible taskbar identities.</returns>
        private nint[] Snapshot()
        {
            if (_fault == DuringArm)
            {
                _ = _hidden.Set();
            }

            return [1, Secondary];
        }

        /// <summary>Delivers synthetic messages to the probe's own queue.</summary>
        private static partial class NativeMethods
        {
            /// <summary>Reads the current guard thread identity.</summary>
            /// <returns>The thread identifier.</returns>
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [LibraryImport("kernel32.dll")]
            internal static partial uint GetCurrentThreadId();

            /// <summary>Creates the queue before the readiness signal.</summary>
            /// <param name="flags">Queue status mask.</param>
            /// <returns>The queue status.</returns>
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [LibraryImport("user32.dll")]
            internal static partial uint GetQueueStatus(uint flags);

            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static partial bool PostThreadMessage(uint thread, uint message, nuint word, nint data);
        }
    }
}
