// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Ntfs;

/// <summary>Read-only discovery of the dedicated NTFS service through the local Service Control Manager.</summary>
internal static partial class NtfsService
{
    /// <summary>Gets the process serving the installed indexer.</summary>
    /// <returns>Zero unless the dedicated service is running.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static uint ProcessId() => Lookup("VeyloraRxIndex", NativeMethods.OpenSCManager);

    /// <summary>Opens a local service for status queries only.</summary>
    /// <param name="name">Registered service name.</param>
    /// <param name="connect">Local manager open operation.</param>
    /// <returns>Process identifier or zero on failure.</returns>
    internal static uint Lookup(string name, Func<nint, nint, uint, nint> connect)
    {
        const uint Connect = 1;
        const uint QueryStatus = 4;
        var manager = connect(0, 0, Connect);
        if (manager == 0)
        {
            return 0;
        }

        try
        {
            var service = NativeMethods.OpenService(manager, name, QueryStatus);
            if (service == 0)
            {
                return 0;
            }

            try
            {
                return Query(service);
            }
            finally
            {
                _ = NativeMethods.CloseServiceHandle(service);
            }
        }
        finally
        {
            _ = NativeMethods.CloseServiceHandle(manager);
        }
    }

    /// <summary>Reads SERVICE_STATUS_PROCESS using a fixed-size native buffer.</summary>
    /// <param name="service">Open service handle.</param>
    /// <returns>Process identifier or zero if unavailable.</returns>
    internal static unsafe uint Query(nint service)
    {
        const int Fields = 9;
        const int Process = 7;
        uint* status = stackalloc uint[Fields];
        return NativeMethods.QueryServiceStatusEx(service, 0, status, Fields * sizeof(uint), out _) != 0
            ? Running(status[0], status[1], status[Process])
            : 0;
    }

    /// <summary>Accepts only a dedicated process in the running state.</summary>
    /// <param name="type">Service type flags.</param>
    /// <param name="state">Current state.</param>
    /// <param name="process">Reported process identifier.</param>
    /// <returns>Eligible process identifier or zero.</returns>
    internal static uint Running(uint type, uint state, uint process)
    {
        const uint OwnProcess = 0x10;
        const uint Active = 4;
        return type == OwnProcess && state == Active ? process : 0;
    }

    /// <summary>Native service status operations.</summary>
    internal static partial class NativeMethods
    {
        /// <summary>Connects to the local service manager.</summary>
        /// <param name="machine">Null for this computer.</param>
        /// <param name="database">Null for active services.</param>
        /// <param name="access">Requested manager rights.</param>
        /// <returns>Owned manager handle or zero on failure.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("advapi32.dll", EntryPoint = "OpenSCManagerW")]
        internal static partial nint OpenSCManager(nint machine, nint database, uint access);

        /// <summary>Opens the named service.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("advapi32.dll", EntryPoint = "OpenServiceW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint OpenService(nint manager, string name, uint access);

        /// <summary>Reads the process status.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("advapi32.dll")]
        internal static unsafe partial int QueryServiceStatusEx(nint service, int level, uint* status, int size, out uint required);

        /// <summary>Releases a service or manager handle.</summary>
        /// <param name="handle">Owned service handle.</param>
        /// <returns>Nonzero on success.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("advapi32.dll")]
        internal static partial int CloseServiceHandle(nint handle);
    }
}
