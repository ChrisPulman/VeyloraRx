// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.IO.MemoryMappedFiles;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises the complete guard protocol through real named kernel objects and simulated native boundaries.</summary>
[System.Diagnostics.DebuggerDisplay("Polls {Polls}")]
internal sealed class GuardScenario : IDisposable
{
    /// <summary>Owns the guard snapshot mapping.</summary>
    private readonly MemoryMappedFile _snapshot;

    /// <summary>Owns the guard readiness event.</summary>
    private readonly EventWaitHandle _ready;

    /// <summary>Owns the guard revocation event.</summary>
    private readonly EventWaitHandle _release;

    /// <summary>Initializes a new instance of the <see cref="GuardScenario"/> class.</summary>
    public GuardScenario()
    {
        _snapshot = MemoryMappedFile.CreateNew($"Local\\VeyloraRx.Snapshot.{Token}", RecoveryConstants.SnapshotBytes);
        _ready = new(false, EventResetMode.ManualReset, $"Local\\VeyloraRx.Ready.{Token}");
        _release = new(false, EventResetMode.ManualReset, $"Local\\VeyloraRx.Release.{Token}");
        Journal = new(Path);
        Operations = new()
        {
            ValidateOwner = (_, _) => ValidOwner && (Registrations == 0 || WindowSurvives),
            MatchesParent = (handle, owner) =>
            {
                ParentChecks++;
                return RealOwner.HasValue ? NativeMethods.MatchesParent(handle, owner) : ParentChecks != RejectCheck;
            },
            OpenProcess = (access, inherit, process) => InvalidHandle ? new SafeProcessHandle(0, false) : NativeMethods.OpenProcess(access, inherit, process),
            Owner = _ => SameExecutable ? RealOwner ?? new(1, 1, 0) : null,
            RegisterHotKey = (_, _, _, _) =>
            {
                Registrations++;
                return HotkeyAvailable;
            },
            UnregisterHotKey = (_, _) =>
            {
                Unregistrations++;
                return true;
            },
            Taskbars = Snapshot,
            WaitForSignal = (owner, release, request, timeout) =>
            {
                OnWait?.Invoke();
                Polls++;
                if (Polls >= ExitPoll)
                {
                    return ExitSignal;
                }

                return Emergency ? RecoveryConstants.GuardHandles : NativeMethods.WaitForSignal(owner, release, request, timeout);
            },
            Responds = _ => Responsive,
            EmergencyRequested = () => Emergency,
            PostMessage = (_, _, _, _) => RecordNotification(),
            HideHost = (_, _) => Withdrawals++,
            HostWithdrawn = CheckVisibility,
            RaiseTaskbar = Raised.Add,
            ReleaseAppBars = (window, process) => ReleasedBars.Add((window, process)),
            Journal = Journal,
            JournalPlatform = Platform,
            Native = new()
            {
                PrimaryVisible = () => PrimaryVisible(),
                ShellWindow = () => ExplorerAvailable ? 1 : 0,
                ExplorerRunning = static () => true,
                StartProcess = _ => StartExplorer(),
                Delay = _ => Delays++,
                RestoreTaskbars = RestoreFallback,
                Capture = handle => LostHandle ? throw new ArgumentException("Window closed.") : new(handle, new(1, 1, Platform.SessionId), SecondaryOnly),
            },
        };
    }

    /// <summary>Gets the private handshake token.</summary>
    public string Token { get; } = System.Security.Cryptography.RandomNumberGenerator.GetHexString(RecoveryConstants.TokenBytes + RecoveryConstants.TokenBytes);

    /// <summary>Gets the explicitly owned durable test journal.</summary>
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"VeyloraRx.Guard.{Guid.NewGuid():N}.journal");

    /// <summary>Gets the real durable journal.</summary>
    public RecoveryJournal Journal { get; }

    /// <summary>Gets the fake exact-lifetime adapter.</summary>
    public FakeJournalPlatform Platform { get; } = new();

    /// <summary>Gets complete replaceable guard boundaries.</summary>
    public GuardOperations Operations { get; }

    /// <summary>Gets or sets owner-window/session validation.</summary>
    public bool ValidOwner { get; set; } = true;

    /// <summary>Gets or sets process-handle acquisition failure.</summary>
    public bool InvalidHandle { get; set; }

    /// <summary>Gets or sets exact parent executable verification.</summary>
    public bool SameExecutable { get; set; } = true;

    /// <summary>Gets or sets emergency-hotkey registration success.</summary>
    public bool HotkeyAvailable { get; set; } = true;

    /// <summary>Gets or sets the bounded visible-taskbar snapshot count.</summary>
    public int Count { get; set; } = 1;

    /// <summary>Gets or sets the fake parent-death turn.</summary>
    public int ExitPoll { get; set; } = 1;

    /// <summary>Gets or sets the wait outcome injected at the chosen turn.</summary>
    public uint ExitSignal { get; set; }

    /// <summary>Gets or sets bounded UI responsiveness.</summary>
    public bool Responsive { get; set; } = true;

    /// <summary>Gets or sets independent emergency input delivery.</summary>
    public bool Emergency { get; set; }

    /// <summary>Gets or sets whether discovery saw only secondary taskbars.</summary>
    public bool SecondaryOnly { get; set; }

    /// <summary>Gets or sets the simulated primary availability check.</summary>
    public Func<bool> PrimaryVisible { get; set; } = static () => true;

    /// <summary>Gets or sets the simulated shell start.</summary>
    public Action LaunchExplorer { get; set; } = static () => { };

    /// <summary>Gets the number of simulated waits.</summary>
    public int Delays { get; private set; }

    /// <summary>Gets or sets the native desktop postcondition.</summary>
    public bool ExplorerAvailable { get; set; } = true;

    /// <summary>Gets or sets a discovery failure after hotkey acquisition.</summary>
    public Exception? DiscoveryFailure { get; set; }

    /// <summary>Gets process-watch turns.</summary>
    public int Polls { get; private set; }

    /// <summary>Gets independent reveal notifications.</summary>
    public int Notifications { get; private set; }

    /// <summary>Gets guarded host-window withdrawals.</summary>
    public int Withdrawals { get; private set; }

    /// <summary>Gets hotkey ownership releases.</summary>
    public int Unregistrations { get; private set; }

    /// <summary>Gets bounded fallback recovery attempts.</summary>
    public int Fallbacks { get; private set; }

    /// <summary>Gets or sets a discovery race before readiness.</summary>
    public bool LostHandle { get; set; }

    /// <summary>Gets whether the real guard readiness acknowledgement was sent.</summary>
    public bool Ready => _ready.WaitOne(0);

    /// <summary>Gets whether the real revocation event was signalled.</summary>
    public bool Released => _release.WaitOne(0);

    /// <summary>Gets the host windows submitted for appbar release.</summary>
    internal List<(nint Window, int Process)> ReleasedBars { get; } = [];

    /// <summary>Gets placement requests in original capture order.</summary>
    internal List<nint> Raised { get; } = [];

    /// <summary>Gets or sets how many checks still observe a visible shell.</summary>
    internal int VisiblePolls { get; init; }

    /// <summary>Gets the number of host visibility observations.</summary>
    internal int VisibilityChecks { get; private set; }

    /// <summary>Gets the guard-created event retained by a simulated repair client.</summary>
    internal EventWaitHandle? Completion { get; private set; }

    /// <summary>Gets or sets a simulated owner action after the guard becomes ready.</summary>
    internal Action? OnWait { get; set; }

    /// <summary>Gets a value indicating whether the host cancels during enumeration.</summary>
    internal bool CancelDiscovery { get; init; }

    /// <summary>Gets or sets a real child process lifetime for native exit tests.</summary>
    internal RecoveryOwner? RealOwner { get; set; }

    /// <summary>Gets or sets the handshake check at which the process identity changes.</summary>
    internal int RejectCheck { get; set; }

    /// <summary>Gets or sets whether the window still belongs to the owner at readiness.</summary>
    internal bool WindowSurvives { get; set; } = true;

    /// <summary>Gets attempted shortcut registrations.</summary>
    internal int Registrations { get; private set; }

    /// <summary>Gets or sets the number of handle identity checks.</summary>
    private int ParentChecks { get; set; }

    /// <summary>Disposes only test-owned kernel handles and journal files.</summary>
    public void Dispose()
    {
        Completion?.Dispose();
        _snapshot.Dispose();
        _ready.Dispose();
        _release.Dispose();
        File.Delete(Path);
        File.Delete($"{Path}.pending");
    }

    /// <summary>Opens the live listener only after the guard has signalled readiness.</summary>
    internal void ObserveCompletion() => Completion ??= EventWaitHandle.OpenExisting(Journal.CompletionName);

    /// <summary>Opens the test host's view of the guard snapshot.</summary>
    /// <param name="owner">Exact host lifetime.</param>
    /// <returns>A disposable view of the private mapping.</returns>
    internal GuardSnapshot OpenSnapshot(RecoveryOwner owner) => new(_snapshot, owner);

    /// <summary>Removes a test-owned handshake object before the guard discovers it.</summary>
    /// <param name="mode">The snapshot, ready event or release event to remove.</param>
    internal void RemoveHandshake(int mode)
    {
        IDisposable[] handles = [_snapshot, _ready, _release];
        handles[mode].Dispose();
    }

    /// <summary>Simulates delayed window withdrawal.</summary>
    /// <param name="host">Host window.</param>
    /// <param name="process">Owner process.</param>
    /// <returns>Whether withdrawal is complete.</returns>
    private bool CheckVisibility(nint host, int process)
    {
        VisibilityChecks++;
        return VisibilityChecks > VisiblePolls;
    }

    /// <summary>Records delivery without posting to the real desktop.</summary>
    /// <returns>Successful delivery.</returns>
    private bool RecordNotification()
    {
        Notifications++;
        return true;
    }

    /// <summary>Runs the simulated launch without starting a Windows process.</summary>
    /// <returns>No process handle.</returns>
    private System.Diagnostics.Process? StartExplorer()
    {
        LaunchExplorer();
        return null;
    }

    /// <summary>Creates fake borrowed handles; none identify actual desktop surfaces.</summary>
    /// <returns>The bounded fake snapshot.</returns>
    private nint[] Snapshot()
    {
        if (CancelDiscovery)
        {
            _ = _release.Set();
            _ready.Dispose();
            _snapshot.Dispose();
            _release.Dispose();
        }

        if (DiscoveryFailure is not null)
        {
            throw DiscoveryFailure;
        }

        var result = new nint[Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = index + 1;
        }

        return result;
    }

    /// <summary>Records a simulated in-memory fallback without touching Windows.</summary>
    /// <param name="windows">The fake borrowed handles.</param>
    /// <returns>Successful fallback completion.</returns>
    private bool RestoreFallback(nint[] windows)
    {
        Fallbacks++;
        return true;
    }
}
