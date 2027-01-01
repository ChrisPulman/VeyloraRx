// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace VeyloraRx.Ntfs;

/// <summary>Validates journal records without requiring filenames or elevated access.</summary>
public sealed partial class NtfsFeed
{
    /// <summary>Queries a bounded window of unprivileged records to prioritize provisional filename results.</summary>
    /// <param name="cursor">Start of the change range in the cached journal.</param>
    /// <param name="end">Expected exclusive end of the same journal.</param>
    /// <param name="token">Search lifetime.</param>
    /// <returns>Whether only regular file data changes were observed. A subsequent inventory is still required.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool HasOnlyDataChanges((long JournalId, long Next) cursor, long end, CancellationToken token) =>
        HasOnlyDataChanges(cursor, end, null, token);

    /// <summary>Requires privileged named records when validating a staged inventory.</summary>
    /// <param name="cursor">Existing checkpoint.</param>
    /// <param name="end">Expected exclusive watermark.</param>
    /// <param name="verify">Matches table identity and name, or null for a provisional preview.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Whether the bounded interval contains only verified data writes.</returns>
    internal bool HasOnlyDataChanges((long JournalId, long Next) cursor, long end, NtfsIndex? verify, CancellationToken token)
    {
        const int MaximumBlocks = 16;
        const long VersionRange = 0x00020002;
        const uint ReadUnprivileged = 0x903AB;
        var start = Position(token);
        if (!Covers(cursor, end, start))
        {
            return false;
        }

        Span<long> request = [cursor.Next, uint.MaxValue, 0, 0, cursor.JournalId, VersionRange];
        var buffer = ArrayPool<byte>.Shared.Rent(Capacity);
        try
        {
            var block = buffer.AsSpan(0, Capacity);
            for (var index = 0; index < MaximumBlocks; index++)
            {
                token.ThrowIfCancellationRequested();
                if (ReadJournal(verify is null ? ReadUnprivileged : Journal, MemoryMarshal.AsBytes(request), block) is not { } length
                    || length is <= sizeof(long) or > Capacity || !DataBlock(block[..length], request[0], end, verify, token, out var next))
                {
                    return false;
                }

                if (next == end)
                {
                    return Position(token).Equals(start);
                }

                request[0] = next;
            }

            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, true);
        }
    }

    /// <summary>Requires a nonempty interval retained by the current journal.</summary>
    /// <param name="cursor">Last accepted checkpoint.</param>
    /// <param name="end">Expected watermark.</param>
    /// <param name="start">Observed journal bounds.</param>
    /// <returns>Whether the interval is available.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Covers((long JournalId, long Next) cursor, long end, (long Id, long First, long Next) start) =>
        cursor.JournalId == start.Id && cursor.Next >= start.First && cursor.Next < end && end == start.Next;

    /// <summary>Rejects ambiguous metadata, an out-of-order record or a cursor outside the requested range.</summary>
    /// <param name="block">Complete native response.</param>
    /// <param name="start">Requested first USN.</param>
    /// <param name="end">Exclusive watermark.</param>
    /// <param name="verify">Optional primary name verifier.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <param name="next">Continuation from the block header.</param>
    /// <returns>Whether every record is a regular file write, extension or truncation.</returns>
    private static bool DataBlock(ReadOnlySpan<byte> block, long start, long end, NtfsIndex? verify, CancellationToken token, out long next)
    {
        const uint Data = 0x7;
        const uint Close = 0x80000000;
        const FileAttributes Recall = (FileAttributes)0x00440000;
        const FileAttributes Excluded = FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline | Recall;
        var last = start - 1;
        var reader = new NtfsRecords.Reader(block, token);
        next = reader.Cursor;
        while (reader.MoveNext())
        {
            var reason = reader.Reason;
            if (reader.Usn <= last || (reason & Data) == 0 || (reason & ~(Data | Close)) != 0 || (reader.Attributes & Excluded) != 0
                || (verify is not null && !verify.MatchesPrimary(reader.File, reader.Parent, reader.FileName)))
            {
                return false;
            }

            last = reader.Usn;
        }

        return last < next && next <= end;
    }
}
