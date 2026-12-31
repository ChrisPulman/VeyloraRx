// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Native volume and Recycle Bin queries.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>Queries disk totals without opening file handles.</summary>
    /// <param name="path">Drive root.</param>
    /// <param name="available">Available to this caller.</param>
    /// <param name="capacity">Caller capacity.</param>
    /// <param name="free">Volume free bytes.</param>
    /// <returns>Nonzero on success.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetDiskFreeSpaceExW(string path, out long available, out long capacity, out long free);

    /// <summary>Reads the shell's summary for this volume.</summary>
    /// <param name="path">Drive root.</param>
    /// <param name="info">SHQUERYRBINFO buffer.</param>
    /// <returns>Shell result code.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int SHQueryRecycleBinW(string path, byte* info);
}
