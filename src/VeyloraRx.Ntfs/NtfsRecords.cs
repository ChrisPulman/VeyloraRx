// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace VeyloraRx.Ntfs;

/// <summary>Validates and visits version two NTFS change journal records without allocating names.</summary>
public static class NtfsRecords
{
    /// <summary>Byte count of the next USN or file reference cursor.</summary>
    private const int CursorSize = sizeof(long);

    /// <summary>Fixed portion of a version two record.</summary>
    private const int HeaderSize = 60;

    /// <summary>Native record alignment.</summary>
    private const int Alignment = 8;

    /// <summary>Version two record identifier.</summary>
    private const ushort Version = 2;

    /// <summary>Version field byte offset.</summary>
    private const int VersionOffset = 4;

    /// <summary>File reference byte offset.</summary>
    private const int FileOffset = 8;

    /// <summary>Parent file reference byte offset.</summary>
    private const int ParentOffset = 16;

    /// <summary>Update sequence number byte offset.</summary>
    private const int UsnOffset = 24;

    /// <summary>Reason flags byte offset.</summary>
    private const int ReasonOffset = 40;

    /// <summary>File attributes byte offset.</summary>
    private const int AttributesOffset = 52;

    /// <summary>Filename byte length field offset.</summary>
    private const int LengthOffset = 56;

    /// <summary>Filename byte offset field offset.</summary>
    private const int NameOffset = 58;

    /// <summary>Visits records while the supplied input block remains alive.</summary>
    /// <param name="block">Native output beginning with its eight byte continuation cursor.</param>
    /// <param name="visitor">Receives file reference, parent reference, USN, reason, attributes and borrowed filename.</param>
    /// <param name="token">Cancels between records.</param>
    /// <returns>The native continuation cursor.</returns>
    /// <exception cref="InvalidDataException">A record is malformed or uses an unsupported version.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static long Visit(ReadOnlySpan<byte> block, Action<ulong, ulong, long, uint, FileAttributes, ReadOnlySpan<char>> visitor, CancellationToken token) =>
        Visit(block, visitor, null, token);

    /// <summary>Validates journal order against this block's own start and continuation before dispatch.</summary>
    /// <param name="block">Native output.</param>
    /// <param name="visitor">Borrowed record consumer.</param>
    /// <param name="start">First permitted USN, or null for unordered input such as an MFT scan.</param>
    /// <param name="token">Request lifetime.</param>
    /// <returns>Native continuation.</returns>
    /// <exception cref="InvalidDataException">A record is malformed or outside its interval.</exception>
    internal static long Visit(ReadOnlySpan<byte> block, Action<ulong, ulong, long, uint, FileAttributes, ReadOnlySpan<char>> visitor, long? start, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(visitor);
        token.ThrowIfCancellationRequested();
        if (block.Length < CursorSize)
        {
            throw new InvalidDataException("The NTFS cursor is truncated.");
        }

        var cursor = BinaryPrimitives.ReadInt64LittleEndian(block);
        var remaining = block[CursorSize..];
        while (!remaining.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = RecordLength(remaining);
            var record = remaining[..length];
            var usn = BinaryPrimitives.ReadInt64LittleEndian(record[UsnOffset..]);
            if (start is { } minimum)
            {
                if (usn < minimum || usn >= cursor)
                {
                    throw new InvalidDataException("NTFS record outside its journal block.");
                }

                start = usn + 1;
            }

            visitor(
                BinaryPrimitives.ReadUInt64LittleEndian(record[FileOffset..]),
                BinaryPrimitives.ReadUInt64LittleEndian(record[ParentOffset..]),
                usn,
                BinaryPrimitives.ReadUInt32LittleEndian(record[ReasonOffset..]),
                (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(record[AttributesOffset..]),
                Name(record));
            remaining = remaining[length..];
        }

        return cursor;
    }

    /// <summary>Checks the fixed record header and bounded aligned length.</summary>
    /// <param name="remaining">Unvisited output bytes.</param>
    /// <returns>Validated record length.</returns>
    /// <exception cref="InvalidDataException">The header or record extent is invalid.</exception>
    private static int RecordLength(ReadOnlySpan<byte> remaining)
    {
        if (remaining.Length < HeaderSize)
        {
            throw new InvalidDataException("The NTFS record header is truncated.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(remaining);
        if (length < HeaderSize || length > remaining.Length || (length % Alignment) != 0
            || BinaryPrimitives.ReadUInt16LittleEndian(remaining[VersionOffset..]) != Version)
        {
            throw new InvalidDataException("The NTFS record length or version is invalid.");
        }

        return (int)length;
    }

    /// <summary>Checks filename bounds, retaining empty names from unprivileged journal output.</summary>
    /// <param name="record">Validated complete record.</param>
    /// <returns>The borrowed UTF-16 filename.</returns>
    /// <exception cref="InvalidDataException">The filename range is invalid.</exception>
    private static ReadOnlySpan<char> Name(ReadOnlySpan<byte> record)
    {
        var length = BinaryPrimitives.ReadUInt16LittleEndian(record[LengthOffset..]);
        var offset = BinaryPrimitives.ReadUInt16LittleEndian(record[NameOffset..]);
        if (length == 0 && offset == 0)
        {
            return [];
        }

        if (offset < HeaderSize || (offset % sizeof(char)) != 0 || (length % sizeof(char)) != 0 || offset > record.Length - length)
        {
            throw new InvalidDataException("The NTFS filename range is invalid.");
        }

        return MemoryMarshal.Cast<byte, char>(record.Slice(offset, length));
    }
}
