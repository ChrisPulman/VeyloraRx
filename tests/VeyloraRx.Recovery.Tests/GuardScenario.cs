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
            ValidateOwner = (_, _) => ValidOwner,
            OpenProcess = (access, inherit, process) => InvalidHandle ? new SafeProcessHandle(0, false) : NativeMethods.OpenProcess(access, inherit, process),
            Owner = _ => SameExecutable ? new(1, 1, 0) : null,
            RegisterHotKey = (_, _, _, _) => HotkeyAvailable,
            UnregisterHotKey = (_, _) =>
            {
                Unregistrations++;
                return true;
            },
            Taskbars = Snapshot,
            WaitForProcess = (_, _) =>
            {
                Polls++;
                return Polls >= ExitPoll ? 0U : RecoveryConstants.WaitTimeout;
            },
            Responds = _ => Responsive,
            EmergencyRequested = () => Emergency,
            PostMessage = (_, _, _, _) =>
            {
                Notifications++;
                return true;
            },
            HideHost = (_, _) => Withdrawals++,
            Journal = Journal,
            JournalPlatform = Platform,
            Native = new()
            {
                ShellWindow = () => ExplorerAvailable ? 1 : 0,
                ExplorerRunning = static () => true,
                StartProcess = static _ => null,
                Delay = static _ => { },
                RestoreTaskbars = RestoreFallback,
                Capture = handle => LostHandle ? throw new ArgumentException("Window closed.") : new(handle, new(1, 1, 0), false),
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

    /// <summary>Gets or sets bounded UI responsiveness.</summary>
    public bool Responsive { get; set; } = true;

    /// <summary>Gets or sets independent emergency input delivery.</summary>
    public bool Emergency { get; set; }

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

    /// <summary>Disposes only test-owned kernel handles and journal files.</summary>
    public void Dispose()
    {
        _snapshot.Dispose();
        _ready.Dispose();
        _release.Dispose();
        File.Delete(Path);
        File.Delete($"{Path}.pending");
    }

    /// <summary>Removes a test-owned handshake object before the guard discovers it.</summary>
    /// <param name="mode">The snapshot, ready event or release event to remove.</param>
    internal void RemoveHandshake(int mode)
    {
        IDisposable[] handles = [_snapshot, _ready, _release];
        handles[mode].Dispose();
    }

    /// <summary>Creates fake borrowed handles; none identify actual desktop surfaces.</summary>
    /// <returns>The bounded fake snapshot.</returns>
    private nint[] Snapshot()
    {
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
