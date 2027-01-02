// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Recovery;

/// <summary>Reads taskbar ownership without allocating process wrappers on each health tick.</summary>
internal static partial class NativeMethods
{
    /// <summary>Checks the role and shell identity before accepting a taskbar.</summary>
    /// <param name="window">The original taskbar identity.</param>
    /// <returns>Whether this surface still belongs to the original Explorer lifetime.</returns>
    internal static bool MatchesTaskbar(in RecoveryWindowIdentity window)
    {
        var handle = (nint)window.Handle;
        var pid = (uint)window.Explorer.ProcessId;
        _ = GetWindowThreadProcessId(GetShellWindow(), out var shell);
        if (shell != pid)
        {
            return false;
        }

        if (TaskbarClassMatches(window) != true || !MatchesShellProcess(window.Explorer))
        {
            return false;
        }

        _ = GetWindowThreadProcessId(handle, out var current);
        return current == pid;
    }

    /// <summary>Distinguishes a recycled handle from an unavailable class lookup.</summary>
    /// <param name="window">The originally captured taskbar role.</param>
    /// <param name="query">Optional class reader for simulated handles.</param>
    /// <returns>True for the original class, false for another class or null for an unknown class.</returns>
    internal static unsafe bool? TaskbarClassMatches(in RecoveryWindowIdentity window, WindowClassQuery? query = null)
    {
        char* buffer = stackalloc char[RecoveryConstants.ClassNameCharacters];
        var length = (query ?? ClassQuery)((nint)window.Handle, buffer, RecoveryConstants.ClassNameCharacters);
        if (length == 0)
        {
            return null;
        }

        var expected = window.Secondary ? SecondaryTaskbarClass : PrimaryTaskbarClass;
        return new ReadOnlySpan<char>(buffer, length).SequenceEqual(expected);
    }

    /// <summary>Checks the actual guard wait handle against the verified host lifetime.</summary>
    /// <param name="parent">Owned process handle used to observe exit.</param>
    /// <param name="owner">Host identity captured during executable validation.</param>
    /// <returns>Whether the handle still identifies that live process.</returns>
    internal static bool MatchesParent(SafeProcessHandle parent, RecoveryOwner owner)
    {
        SafeHandleMarshaller<SafeProcessHandle>.ManagedToUnmanagedIn lease = default;
        try
        {
            lease.FromManaged(parent);
            var handle = lease.ToUnmanaged();
            return GetProcessId(handle) == (uint)owner.ProcessId
                && HasCreationTime(handle, owner.CreationTicks)
                && WaitForSingleObject(handle, 0) == RecoveryConstants.WaitTimeout
                && HasActiveExitCode(handle);
        }
        finally
        {
            lease.Free();
        }
    }

    /// <summary>Rejects an exit status already published before the process wait becomes signalled.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <returns>Whether Windows reports STILL_ACTIVE. The wait check remains necessary for exit code 259.</returns>
    internal static bool HasActiveExitCode(nint process)
    {
        const uint StillActive = 259;
        return GetExitCodeProcess(process, out var code) != 0 && code == StillActive;
    }

    /// <summary>Uses one scoped process handle for creation time, image and liveness.</summary>
    /// <param name="owner">The journal identity.</param>
    /// <returns>Whether all lifetime checks passed.</returns>
    internal static bool MatchesShellProcess(RecoveryOwner owner)
    {
        var pid = (uint)owner.ProcessId;
        var process = OpenIdentityProcess(RecoveryConstants.QueryProcessAccess | RecoveryConstants.SynchronizeAccess, 0, pid);
        if (process == 0)
        {
            return false;
        }

        try
        {
            return HasCreationTime(process, owner.CreationTicks)
                && HasSession(pid, owner.SessionId)
                && HasExplorerImage(process)
                && WaitForSingleObject(process, 0) == RecoveryConstants.WaitTimeout;
        }
        finally
        {
            _ = CloseHandle(process);
        }
    }

    /// <summary>Compares the raw file time using the journal's UTC tick epoch.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <param name="ticks">The original creation time.</param>
    /// <returns>Whether the creation time was read and matched.</returns>
    internal static bool HasCreationTime(nint process, long ticks) =>
        GetProcessTimes(process, out var creation, out _, out _, out _) != 0 && DateTime.FromFileTimeUtc(creation).Ticks == ticks;

    /// <summary>Verifies the interactive session while the process handle is held.</summary>
    /// <param name="pid">Windows process ID.</param>
    /// <param name="expected">Captured session.</param>
    /// <returns>Whether the session was read and matched.</returns>
    internal static bool HasSession(uint pid, int expected) =>
        ProcessIdToSessionId(pid, out var session) && session == expected;

    /// <summary>Checks the full executable path using a bounded stack buffer.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <returns>Whether the executable is Windows Explorer.</returns>
    internal static unsafe bool HasExplorerImage(nint process)
    {
        char* buffer = stackalloc char[RecoveryConstants.ImagePathCharacters];
        uint length = RecoveryConstants.ImagePathCharacters;
        return ReadIdentityImage(process, 0, buffer, ref length) != 0
            && new ReadOnlySpan<char>(buffer, (int)length).Equals(ExplorerPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Opens a read-only process handle scoped to one check.</summary>
    /// <param name="access">Query and synchronization access mask.</param>
    /// <param name="inherit">Zero for a private handle.</param>
    /// <param name="pid">Recorded Explorer process identifier.</param>
    /// <returns>Owned handle or zero on failure.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "OpenProcess")]
    private static partial nint OpenIdentityProcess(uint access, int inherit, uint pid);

    /// <summary>Calls the Windows ReadIdentityImage operation for the borrowed process handle.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <param name="flags">Zero to request the Win32 path.</param>
    /// <param name="buffer">Destination path buffer.</param>
    /// <param name="length">Capacity on input and copied length on success.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    private static unsafe partial int ReadIdentityImage(nint process, uint flags, char* buffer, ref uint length);

    /// <summary>Reads process exit status on the retained handle.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <param name="code">Process exit status or STILL_ACTIVE.</param>
    /// <returns>Nonzero when the query succeeded.</returns>
    [LibraryImport("kernel32.dll")]
    private static partial int GetExitCodeProcess(nint process, out uint code);

    /// <summary>Reads the PID from the retained process object.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <returns>Process identifier or zero on failure.</returns>
    [LibraryImport("kernel32.dll")]
    private static partial uint GetProcessId(nint process);

    /// <summary>Calls the Windows GetProcessTimes operation for the borrowed process handle.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <param name="creation">Creation file time.</param>
    /// <param name="exit">Exit file time.</param>
    /// <param name="kernel">Kernel execution time.</param>
    /// <param name="user">User execution time.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("kernel32.dll")]
    private static partial int GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);

    /// <summary>Calls the Windows WaitForSingleObject operation for the borrowed process handle.</summary>
    /// <param name="process">Borrowed process handle.</param>
    /// <param name="timeout">Maximum wait in milliseconds.</param>
    /// <returns>Wait status for process termination.</returns>
    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(nint process, uint timeout);

    /// <summary>Calls the Windows CloseHandle operation for the borrowed process handle.</summary>
    /// <param name="handle">Owned process handle.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);
}
