// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace VeyloraRx.Windows;

/// <summary>Read-only per-volume totals reported to the current user.</summary>
/// <param name="Free">Caller-available bytes.</param>
/// <param name="Total">Caller-visible capacity.</param>
/// <param name="Items">Recycled item count when supported.</param>
/// <param name="Recycled">Bytes held in the Recycle Bin.</param>
internal readonly record struct DriveSpace(long? Free, long? Total, long? Items, long? Recycled)
{
    /// <summary>Queries Windows on a worker without enumerating deleted names.</summary>
    /// <param name="root">Mounted drive root.</param>
    /// <returns>Available measurements, with unknown fields left unset.</returns>
    internal static unsafe DriveSpace Read(string root)
    {
        using var apartment = new ShellApartment();

        // shellapi.h packs SHQUERYRBINFO on x86 and aligns its two LARGE_INTEGER fields on Win64.
        const int MaximumSize = 24;
        byte* buffer = stackalloc byte[MaximumSize];
        Span<byte> info = new(buffer, IntPtr.Size + sizeof(long) + sizeof(long));
        info.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(info, info.Length);
        var space = NativeMethods.GetDiskFreeSpaceExW(root, out var free, out var total, out _);
        var status = NativeMethods.SHQueryRecycleBinW(root, buffer);
        return Decode(space, free, total, status, info);
    }

    /// <summary>Distinguishes empty media and bins from failed queries.</summary>
    /// <param name="space">Disk query success flag.</param>
    /// <param name="free">Free bytes.</param>
    /// <param name="total">Capacity in bytes.</param>
    /// <param name="status">Shell result code.</param>
    /// <param name="info">Initialized native bin information.</param>
    /// <returns>Independent disk and bin results.</returns>
    internal static DriveSpace Decode(int space, long free, long total, int status, ReadOnlySpan<byte> info)
    {
        var bytes = BinaryPrimitives.ReadInt64LittleEndian(info[IntPtr.Size..]);
        var count = BinaryPrimitives.ReadInt64LittleEndian(info[^sizeof(long)..]);
        var known = status == 0 && bytes >= 0 && count >= 0;
        return new(space != 0 ? free : null, space != 0 ? total : null, known ? count : null, known ? bytes : null);
    }
}
