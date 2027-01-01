// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace VeyloraRx.Ntfs;

/// <summary>Validates and visits version two NTFS change journal records without allocating names.</summary>
public static class NtfsRecords
{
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
        var reader = new Reader(block, token);
        while (reader.MoveNext())
        {
            var usn = reader.Usn;
            if (start is { } minimum)
            {
                if (usn < minimum || usn >= reader.Cursor)
                {
                    throw new InvalidDataException("NTFS record outside its journal block.");
                }

                start = usn + 1;
            }

            visitor(reader.File, reader.Parent, usn, reader.Reason, reader.Attributes, reader.FileName);
        }

        return reader.Cursor;
    }

    /// <summary>Walks one borrowed native block without allocating a visitor or copying filenames.</summary>
    internal ref struct Reader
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

        /// <summary>Cancellation lifetime of the enclosing read.</summary>
        private readonly CancellationToken _token;

        /// <summary>Unconsumed native records.</summary>
        private ReadOnlySpan<byte> _remaining;

        /// <summary>Validated record at the current position.</summary>
        private ReadOnlySpan<byte> _record;

        /// <summary>Initializes a new instance of the <see cref="Reader"/> struct.</summary>
        /// <param name="block">Native cursor followed by records.</param>
        /// <param name="token">Read lifetime.</param>
        /// <exception cref="InvalidDataException">The continuation is missing.</exception>
        internal Reader(ReadOnlySpan<byte> block, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (block.Length < CursorSize)
            {
                throw new InvalidDataException("The NTFS cursor is truncated.");
            }

            _token = token;
            Cursor = BinaryPrimitives.ReadInt64LittleEndian(block);
            _remaining = block[CursorSize..];
        }

        /// <summary>Gets the exclusive native continuation.</summary>
        internal readonly long Cursor { get; }

        /// <summary>Gets the complete file reference.</summary>
        internal readonly ulong File => BinaryPrimitives.ReadUInt64LittleEndian(_record[FileOffset..]);

        /// <summary>Gets the parent reference.</summary>
        internal readonly ulong Parent => BinaryPrimitives.ReadUInt64LittleEndian(_record[ParentOffset..]);

        /// <summary>Gets the journal sequence number.</summary>
        internal readonly long Usn => BinaryPrimitives.ReadInt64LittleEndian(_record[UsnOffset..]);

        /// <summary>Gets the accumulated reasons.</summary>
        internal readonly uint Reason => BinaryPrimitives.ReadUInt32LittleEndian(_record[ReasonOffset..]);

        /// <summary>Gets the observed file attributes.</summary>
        internal readonly FileAttributes Attributes => (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(_record[AttributesOffset..]);

        /// <summary>Gets the validated borrowed filename, possibly redacted.</summary>
        internal ReadOnlySpan<char> FileName { get; private set; }

        /// <summary>Validates the next record before exposing any fields.</summary>
        /// <returns>Whether another record was available.</returns>
        internal bool MoveNext()
        {
            if (_remaining.IsEmpty)
            {
                return false;
            }

            _token.ThrowIfCancellationRequested();
            var length = RecordLength(_remaining);
            _record = _remaining[..length];
            FileName = Name(_record);
            _remaining = _remaining[length..];
            return true;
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
}
