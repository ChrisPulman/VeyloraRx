// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.InteropServices;

namespace VeyloraRx.Metrics;

/// <summary>Calls the Windows resource APIs.</summary>
internal sealed partial class WindowsMetricsApi : IWindowsMetricsApi
{
    /// <inheritdoc />
    public bool GetCpuTimes(out CpuTimes value)
    {
        var result = GetSystemTimes(out var idle, out var kernel, out var user);
        value = new(idle, kernel, user);
        return result != 0;
    }

    /// <inheritdoc />
    public unsafe bool GetMemoryPercent(out int value)
    {
        const uint MemoryStatusSize = 64;

        // MEMORYSTATUSEX is 64 bytes; its first two DWORDs are length and memory load.
        ulong* buffer = stackalloc ulong[8];
        buffer[0] = MemoryStatusSize;
        var result = GlobalMemoryStatusEx(buffer);
        value = (int)((uint*)buffer)[1];
        return result != 0;
    }

    /// <inheritdoc />
    public unsafe bool GetPowerStatus(out byte ac, out byte flags, out byte charge)
    {
        // SYSTEM_POWER_STATUS is 12 bytes; the first three bytes are AC, flags, and charge.
        uint* buffer = stackalloc uint[3];
        buffer[0] = 0;
        var result = GetSystemPowerStatus(buffer);
        var bytes = (byte*)buffer;
        ac = bytes[0];
        flags = bytes[1];
        charge = bytes[2];
        return result != 0;
    }

    /// <summary>Reads accumulated system CPU times.</summary>
    /// <param name="idleTime">Idle time.</param>
    /// <param name="kernelTime">Kernel time.</param>
    /// <param name="userTime">User time.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    /// <summary>Reads physical memory status.</summary>
    /// <param name="status">A pointer to a MEMORYSTATUSEX buffer.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static unsafe partial int GlobalMemoryStatusEx(ulong* status);

    /// <summary>Reads system power status.</summary>
    /// <param name="status">A pointer to a SYSTEM_POWER_STATUS buffer.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static unsafe partial int GetSystemPowerStatus(uint* status);
}
