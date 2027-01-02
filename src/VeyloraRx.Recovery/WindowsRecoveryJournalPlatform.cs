// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.ComponentModel;
using System.Diagnostics;

namespace VeyloraRx.Recovery;

/// <summary>Checks exact Windows process lifetimes before durable recovery mutations.</summary>
[DebuggerDisplay("Session {SessionId}")]
public sealed class WindowsRecoveryJournalPlatform : IRecoveryJournalPlatform, ITaskbarReplay
{
    /// <summary>Provides the process-lifetime lookup boundary.</summary>
    private readonly Func<int, Process> _lookup;

    /// <summary>Provides the exact window-class verification boundary.</summary>
    private readonly Func<nint, bool>? _verify;

    /// <summary>Provides bounded native visibility changes.</summary>
    private readonly Func<nint, bool, bool> _setVisible;

    /// <summary>Initializes a new instance of the <see cref="WindowsRecoveryJournalPlatform"/> class.</summary>
    public WindowsRecoveryJournalPlatform()
    {
        _lookup = Process.GetProcessById;
        _setVisible = NativeMethods.SetTaskbarVisibility;
        Batch = new();
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsRecoveryJournalPlatform"/> class with replaceable native boundaries.</summary>
    /// <param name="lookup">The process lifetime lookup.</param>
    /// <param name="verify">The exact Explorer window verifier.</param>
    /// <param name="setVisible">The guarded visibility setter.</param>
    public WindowsRecoveryJournalPlatform(Func<int, Process> lookup, Func<nint, bool> verify, Func<nint, bool, bool> setVisible)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(verify);
        ArgumentNullException.ThrowIfNull(setVisible);
        _lookup = lookup;
        _verify = verify;
        _setVisible = setVisible;
    }

    /// <summary>Gets the current exact process identity.</summary>
    public static RecoveryOwner CurrentOwner { get; } = IdentifyCurrentProcess();

    /// <summary>Gets the per-user, per-session journal location.</summary>
    public static string JournalPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VeyloraRx", "recovery", $"session-{CurrentOwner.SessionId}.journal");

    /// <inheritdoc/>
    TaskbarBatch? ITaskbarReplay.Batch => Batch;

    /// <inheritdoc/>
    public int SessionId => CurrentOwner.SessionId;

    /// <summary>Gets the native show operations for the production adapter.</summary>
    private TaskbarBatch? Batch { get; }

    /// <summary>Captures an originally visible taskbar with its exact Explorer lifetime.</summary>
    /// <param name="window">The verified taskbar handle.</param>
    /// <returns>The captured recovery identity.</returns>
    public static RecoveryWindowIdentity Capture(nint window)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window, out uint processId);
        using var process = Process.GetProcessById((int)processId);
        return new(window.ToInt64(), Identify(process), NativeMethods.IsSecondaryTaskbar(window));
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsAlive(RecoveryOwner owner) => CheckLifetime(owner) ?? true;

    /// <inheritdoc/>
    public bool Matches(RecoveryWindowIdentity window)
    {
        if (_verify is null)
        {
            return NativeMethods.MatchesTaskbar(window);
        }

        _ = NativeMethods.GetWindowThreadProcessId((nint)window.Handle, out uint processId);
        return processId == (uint)window.Explorer.ProcessId && CheckLifetime(window.Explorer) == true
            && _verify((nint)window.Handle) && NativeMethods.IsSecondaryTaskbar((nint)window.Handle) == window.Secondary;
    }

    /// <inheritdoc/>
    public bool IsGone(RecoveryWindowIdentity window)
    {
        var handle = (nint)window.Handle;
        _ = NativeMethods.GetWindowThreadProcessId(handle, out var current);
        if ((current != 0 && current != (uint)window.Explorer.ProcessId) || !NativeMethods.IsWindow(handle))
        {
            return true;
        }

        // A handle may be reused by another window in the same surviving Explorer process.
        // Only a successful class lookup can prove that the original taskbar is gone.
        return CheckLifetime(window.Explorer) switch
        {
            false => true,
            true when _verify is null => NativeMethods.TaskbarClassMatches(window) == false,
            _ => false,
        };
    }

    /// <inheritdoc/>
    public bool SetVisible(RecoveryWindowIdentity window, bool visible) =>
        Matches(window) && _setVisible((nint)window.Handle, visible);

    /// <summary>Captures the immutable identity once for this process lifetime.</summary>
    /// <returns>The host process identity.</returns>
    private static RecoveryOwner IdentifyCurrentProcess()
    {
        using var process = Process.GetCurrentProcess();
        return Identify(process);
    }

    /// <summary>Reads process creation identity without relying on PID alone.</summary>
    /// <param name="process">The owned process object.</param>
    /// <returns>The exact process identity.</returns>
    private static RecoveryOwner Identify(Process process) => new(process.Id, process.StartTime.ToUniversalTime().Ticks, process.SessionId);

    /// <summary>Distinguishes an inaccessible process from a verified match or a stale identity.</summary>
    /// <param name="owner">Expected process lifetime and session.</param>
    /// <returns>Null preserves the journal but never authorizes a visibility change.</returns>
    private bool? CheckLifetime(RecoveryOwner owner)
    {
        try
        {
            using var process = _lookup(owner.ProcessId);
            return !process.HasExited && Identify(process) == owner;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
