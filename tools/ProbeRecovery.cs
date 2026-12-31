// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Recovery/VeyloraRx.Recovery.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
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

if (args.Length != 0)
{
    var id = Guid.ParseExact(Environment.GetEnvironmentVariable("VEYLORARX_PROBE_ID")!, "N");
    using var child = new ProbeRecovery(id, Environment.GetEnvironmentVariable("VEYLORARX_PROBE_MODE")!, false);
    return args is ["--owner"] ? child.RunOwner() : child.RunGuard(args);
}

foreach (var fault in new[]
{
    ProbeRecovery.DuringArm, ProbeRecovery.Emergency, ProbeRecovery.Retry, ProbeRecovery.Fallback,
    ProbeRecovery.Partial, ProbeRecovery.ExitOwner, ProbeRecovery.MissingJournal, "guard-exit", "restore", "stalled", ProbeRecovery.ExitBoth,
})
{
    using var scenario = new ProbeRecovery(Guid.NewGuid(), fault, true);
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
    internal sealed class ProbeRecovery : IRecoveryJournalPlatform, IDisposable
    {
        /// <summary>Reveals before the guard can acknowledge readiness.</summary>
        internal const string DuringArm = "reveal-during-arm";

        /// <summary>Requests emergency recovery while UI notification fails.</summary>
        internal const string Emergency = "emergency";

        /// <summary>Rejects the first attempt to show a surface.</summary>
        internal const string Retry = "retry-show";

        /// <summary>Reject both journal attempts until the independent snapshot has restored visibility.</summary>
        internal const string Fallback = "snapshot-fallback";

        /// <summary>Identifies the partial-hide fixture state.</summary>
        internal const string Partial = "partial-hide";

        /// <summary>Identifies the owner-exit fixture state.</summary>
        internal const string ExitOwner = "owner-exit";

        /// <summary>Removes the journal after verified mutation and exits the host.</summary>
        internal const string MissingJournal = "owner-exit-lost-journal";

        /// <summary>Identifies the both-exit fixture state.</summary>
        internal const string ExitBoth = "both-exit";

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

        /// <summary>Indicates the owner has entered the fault phase.</summary>
        private readonly EventWaitHandle _hidden;

        /// <summary>Signals guard cleanup or intentional loss.</summary>
        private readonly EventWaitHandle _guardDone;

        /// <summary>Real process lifetime checks.</summary>
        private readonly WindowsRecoveryJournalPlatform _identity = new();

        /// <summary>Initializes a new instance of the <see cref="ProbeRecovery"/> class.</summary>
        /// <param name="id">Fixture ID.</param>
        /// <param name="fault">Fault type.</param>
        /// <param name="coordinator">Whether this process owns the temporary directory.</param>
        internal ProbeRecovery(Guid id, string fault, bool coordinator)
        {
            _id = id;
            _fault = fault;
            _coordinator = coordinator;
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
            _guardDone = new(false, EventResetMode.ManualReset, $@"Local\VeyloraRx.Probe.{id:N}.done");
        }

        /// <inheritdoc/>
        public int SessionId => _identity.SessionId;

        /// <summary>Gets the evidence of a refused restore.</summary>
        private string RetryMarker => Path.Combine(_root, Retry);

        /// <summary>Gets the expected owner exit code for this fault.</summary>
        private int ExpectedCode => _fault is Partial or ExitOwner or MissingJournal or ExitBoth ? AbruptExit : 0;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsAlive(RecoveryOwner owner) => _identity.IsAlive(owner);

        /// <inheritdoc/>
        public bool Matches(RecoveryWindowIdentity window) =>
            window.Handle is 1 or Secondary && window.Explorer.SessionId == SessionId;

        /// <inheritdoc/>
        public bool SetVisible(RecoveryWindowIdentity window, bool visible)
        {
            if (!Matches(window) || !HasIntent(visible))
            {
                return false;
            }

            if (!visible && _fault == DuringArm)
            {
                throw new InvalidOperationException("A pending reveal must prevent the first mutation.");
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
            if (!visible && _fault == Partial)
            {
                // Die in the mutation, before Hide can flush its completion marker.
                _ = _hidden.Set();
                Environment.Exit(AbruptExit);
            }

            return true;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _hidden.Dispose();
            _guardDone.Dispose();
            if (_coordinator)
            {
                Directory.Delete(_root, true);
            }
        }

        /// <summary>Runs one case and measures the time through observed completion.</summary>
        /// <param name="output">Destination for the timing and verification record.</param>
        /// <returns>Whether all postconditions held.</returns>
        internal bool Measure(TextWriter output)
        {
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
            if (_fault == "restore" && !repair.RestoreExplorer())
            {
                return false;
            }

            if (!owner.WaitForExit(Timeout) || !_guardDone.WaitOne(Timeout))
            {
                return false;
            }

            if (_fault == ExitBoth && !repair.RestoreExplorer())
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
            if (_fault == DuringArm)
            {
                return session.Begin(1, Reveal, _hidden) ? 1 : 0;
            }

            if (!session.Begin(1, Reveal))
            {
                return 1;
            }

            if (_fault == MissingJournal)
            {
                File.Delete(_path);
            }

            _ = _hidden.Set();
            if (_fault is ExitOwner or MissingJournal)
            {
                Environment.Exit(AbruptExit);
            }

            if (!_guardDone.WaitOne(Timeout))
            {
                return 1;
            }

            if (_fault == ExitBoth)
            {
                Environment.Exit(AbruptExit);
            }

            return SpinWait.SpinUntil(() => !session.CheckHealth(), Timeout) ? 0 : 1;
        }

        /// <summary>Runs the production watchdog against the real owner process.</summary>
        /// <param name="arguments">Standard guard invocation.</param>
        /// <returns>Guard exit status.</returns>
        internal int RunGuard(string[] arguments)
        {
            var operations = new GuardOperations
            {
                Journal = _journal,
                JournalPlatform = this,
                Native = Native(),
                ValidateOwner = static (_, window) => window == 1,
                RegisterHotKey = static (_, _, _, _) => true,
                UnregisterHotKey = static (_, _) => true,
                Taskbars = Snapshot,
                Responds = _ => _fault != "stalled",
                EmergencyRequested = GuardFault,
                PostMessage = static (_, _, _, _) => false,
                HideHost = static (_, _) => { },
            };
            var status = RecoveryGuard.Run(int.Parse(arguments[1], CultureInfo.InvariantCulture), 1, Reveal, arguments[4], operations);
            if (status == 0 || (_fault == Fallback && File.Exists(RetryMarker) && File.Exists(_path)))
            {
                _ = _guardDone.Set();
            }

            return status;
        }

        /// <summary>Checks visibility, replay and the exit code.</summary>
        /// <param name="code">Observed status.</param>
        /// <param name="repair">Independent repair host.</param>
        /// <returns>Whether the probe passed.</returns>
        private bool Validate(int? code, WindowsRecoveryPlatform repair) =>
            code == ExpectedCode && !File.Exists(_path) && RetryObserved()
                && File.ReadAllText(Surface(1)) == Visible && File.ReadAllText(Surface(Secondary)) == Visible
                && File.ReadAllText(Surface(Untouched)) == Hidden && repair.RestoreExplorer();

        /// <summary>Builds a recovery host isolated from Explorer.</summary>
        /// <returns>Probe host.</returns>
        private WindowsRecoveryPlatform Platform() => new(_journal, this, Native());

        /// <summary>Replaces the native shell boundary.</summary>
        /// <returns>Simulated native operations.</returns>
        private RecoveryNativeOperations Native() => new()
        {
            ShellWindow = static () => 1,
            IsTaskbar = static h => h is 1 or Secondary,
            Capture = h => new(h, new(1, 1, SessionId), h == Secondary),
            HideHost = static _ => { },
            RestoreTaskbars = FallbackShow,
        };

        /// <summary>Locates the simulated taskbar state.</summary>
        /// <param name="handle">Simulated taskbar handle.</param>
        /// <returns>Fixture path.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private string Surface(long handle) => Path.Combine(_root, $"bar-{handle}");

        /// <summary>Injects guard loss only after an acknowledged hide.</summary>
        /// <returns>False while the guard is running.</returns>
        private bool GuardFault()
        {
            if (_fault is Emergency or Retry or Fallback)
            {
                return _hidden.WaitOne(0);
            }

            if (_fault is "guard-exit" or ExitBoth && _hidden.WaitOne(0))
            {
                _ = _guardDone.Set();
                Environment.Exit(AbruptExit);
            }

            return false;
        }

        /// <summary>Requires a durable record before hiding and permits recovery after deliberate journal loss.</summary>
        /// <param name="visible">Whether the guard is restoring the original surface.</param>
        /// <returns>Whether the operation has a valid fixture intent.</returns>
        private bool HasIntent(bool visible) => File.Exists(_path) || (visible && _fault == MissingJournal);

        /// <summary>Checks whether a restore failure must be injected.</summary>
        /// <param name="window">Simulated surface identity.</param>
        /// <param name="visible">Requested state.</param>
        /// <returns>True only on the first attempt to show the secondary surface.</returns>
        private bool RejectFirstShow(in RecoveryWindowIdentity window, bool visible) =>
            visible && _fault == Retry && window.Handle == Secondary && !File.Exists(RetryMarker);

        /// <summary>Verifies that retry injection ran when requested.</summary>
        /// <returns>Whether the fault was exercised.</returns>
        private bool RetryObserved() => _fault is not (Retry or Fallback) || File.Exists(RetryMarker);

        /// <summary>Forces both visibility retries to fail before emergency repair.</summary>
        /// <param name="window">The simulated taskbar.</param>
        /// <param name="visible">Requested visibility.</param>
        /// <returns>Whether the independent snapshot is still required.</returns>
        private bool RejectUntilFallback(in RecoveryWindowIdentity window, bool visible) =>
            visible && _fault == Fallback && window.Handle == Secondary && !File.Exists(RetryMarker);

        /// <summary>Marks a successful emergency show without removing the outstanding transaction.</summary>
        /// <param name="handles">A verified originally visible surface.</param>
        /// <returns>Whether the fallback was expected.</returns>
        private bool FallbackShow(nint[] handles)
        {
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
    }
}
