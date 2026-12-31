// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace VeyloraRx.Ntfs;

/// <summary>Discovers hard links without resolving a rejected primary pathname.</summary>
public static partial class NtfsAccess
{
    /// <summary>Opens only the file reference under the current token. No name is authorized by this open.</summary>
    /// <param name="drive">Validated drive letter.</param>
    /// <param name="serial">Expected volume serial.</param>
    /// <param name="reference">Full file ID.</param>
    /// <param name="candidate">Receives untrusted file, parent and component for independent authorization.</param>
    /// <param name="token">Request deadline.</param>
    /// <returns>Verified link count or zero if the reference could not be verified.</returns>
    internal static uint Alternatives(char drive, uint serial, ulong reference, Action<ulong, ulong, ReadOnlySpan<char>> candidate, CancellationToken token)
    {
        const int Prefix = 7;
        Span<char> path = stackalloc char[Prefix + (sizeof(ulong) / sizeof(char))];
        @"\??\C:\".CopyTo(path);
        const int DriveOffset = 4;
        path[DriveOffset] = drive;
        MemoryMarshal.Write(MemoryMarshal.AsBytes(path[Prefix..]), in reference);
        var handle = Open(0, path, false, true);
        if (handle == 0)
        {
            return 0;
        }

        try
        {
            if (!Nullable.Equals<(uint, ulong)>(Inspect(handle, out var count), (serial, reference)))
            {
                return 0;
            }

            if (count > 1)
            {
                ReadLinks(handle, reference, count, candidate, token);
            }

            return count;
        }
        finally
        {
            _ = NativeMethods.CloseHandle(handle);
        }
    }

    /// <summary>Reads a bounded FILE_LINKS_INFORMATION response for an inspected handle.</summary>
    /// <param name="handle">Synchronous handle.</param>
    /// <param name="reference">Expected file ID.</param>
    /// <param name="count">Observed link count.</param>
    /// <param name="candidate">Independent authorization callback.</param>
    /// <param name="token">Request lifetime.</param>
    /// <exception cref="InvalidDataException">The name set changed or could not be read.</exception>
    internal static unsafe void ReadLinks(nint handle, ulong reference, uint count, Action<ulong, ulong, ReadOnlySpan<char>> candidate, CancellationToken token)
    {
        const int MaximumLinks = 1024;
        const int MaximumEntry = 536;
        const int HardLinks = 46;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, (uint)MaximumLinks);
        var capacity = sizeof(long) + ((int)count * MaximumEntry);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            nuint* status = stackalloc nuint[2];
            fixed (byte* data = buffer.AsSpan(0, capacity))
            {
                if (NativeMethods.NtQueryInformationFile(handle, status, data, capacity, HardLinks) != 0)
                {
                    throw new InvalidDataException("NTFS link query failed.");
                }
            }

            ParseLinks(buffer.AsSpan(0, checked((int)status[1])), reference, count, candidate, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, true);
        }
    }

    /// <summary>Checks native offsets and the count before the packed image may be published.</summary>
    /// <param name="block">Native response.</param>
    /// <param name="reference">Expected file.</param>
    /// <param name="count">Expected number of entries.</param>
    /// <param name="candidate">Rechecks each path under the caller identity.</param>
    /// <param name="token">Request deadline.</param>
    /// <exception cref="InvalidDataException">Invalid link data.</exception>
    internal static void ParseLinks(ReadOnlySpan<byte> block, ulong reference, uint count, Action<ulong, ulong, ReadOnlySpan<char>> candidate, CancellationToken token)
    {
        const int Header = 8;
        const int Parent = 8;
        const int Length = 16;
        const int Name = 20;
        if (block.Length < Header || BinaryPrimitives.ReadUInt32LittleEndian(block[sizeof(uint)..]) != count)
        {
            throw new InvalidDataException("NTFS link count changed.");
        }

        var entry = block[Header..];
        while (count != 0)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Length < Name)
            {
                throw new InvalidDataException("Truncated NTFS link.");
            }

            var next = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            var parent = BinaryPrimitives.ReadUInt64LittleEndian(entry[Parent..]);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(entry[Length..]);
            var text = MemoryMarshal.Cast<byte, char>(entry[Name..]);
            if (length > text.Length || !Valid(text[..(int)length]))
            {
                throw new InvalidDataException("Invalid NTFS link component.");
            }

            count--;
            if (count == 0 ? next != 0 : next < Name + (length * sizeof(char)) || next > entry.Length)
            {
                throw new InvalidDataException("Invalid NTFS link offset.");
            }

            candidate(reference, parent, text[..(int)length]);
            entry = entry[(int)next..];
        }
    }

    /// <summary>Queries the hard-link list on a synchronous NTFS handle.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Returns the native status and completed byte count.</summary>
        /// <param name="handle">Synchronous file handle.</param>
        /// <param name="status">Native completion status.</param>
        /// <param name="output">Link list buffer.</param>
        /// <param name="length">Available bytes.</param>
        /// <param name="informationClass">Requested information.</param>
        /// <returns>Native status.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("ntdll.dll")]
        internal static unsafe partial int NtQueryInformationFile(nint handle, nuint* status, byte* output, int length, int informationClass);
    }
}
