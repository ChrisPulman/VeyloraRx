// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.ComponentModel;
using System.Runtime.InteropServices;
using CheckpointRange = ((long JournalId, long Next) Start, long Next);
using ReadBlock = System.Func<uint, System.ReadOnlySpan<byte>, System.Span<byte>, int>;
using VisitRecord = System.Action<ulong, ulong, long, uint, System.IO.FileAttributes, System.ReadOnlySpan<char>>;

namespace VeyloraRx.Ntfs;

/// <summary>Streams one NTFS baseline and resumes journal replay at a validated volume cursor.</summary>
[System.Diagnostics.DebuggerDisplay("NTFS feed ({_read.Method.Name})")]
public sealed partial class NtfsFeed
{
    /// <summary>Query a journal without creating or resizing it.</summary>
    private const uint Query = 0x900F4;

    /// <summary>Enumerate the master file table.</summary>
    private const uint Enumerate = 0x900B3;

    /// <summary>Read named journal records.</summary>
    private const uint Journal = 0x900BB;

    /// <summary>Bound the native output buffer per reader.</summary>
    private const int Capacity = 64 * 1024;

    /// <summary>Volume-specific control operation.</summary>
    private readonly ReadBlock _read;

    /// <summary>Initializes a new instance of the <see cref="NtfsFeed"/> class.</summary>
    /// <param name="read">Read-only control operation bound to a single open volume.</param>
    public NtfsFeed(ReadBlock read) => _read = read;

    /// <summary>Samples the next journal position without reading any filenames.</summary>
    /// <param name="token">Cancellation lifetime.</param>
    /// <returns>Volume checkpoint used to detect uninterrupted, unchanged volumes.</returns>
    public (long JournalId, long Next) Checkpoint(CancellationToken token)
    {
        var position = Position(token);
        return (position.Id, position.Next);
    }

    /// <summary>Enumerates the MFT and catches up changes overlapping that enumeration.</summary>
    /// <param name="visit">Receives borrowed records. Discard the generation on failure.</param>
    /// <param name="token">Stops between control operations or records.</param>
    /// <returns>Resume position for this volume generation.</returns>
    public (long JournalId, long Next) Capture(VisitRecord visit, CancellationToken token)
    {
        var start = Position(token);
        Baseline(visit, token);
        return Replay((start.Id, start.Next), visit, token);
    }

    /// <summary>Reads through a fixed journal watermark. The caller must rebuild after a discontinuity.</summary>
    /// <param name="cursor">Position committed with the previous generation.</param>
    /// <param name="visit">Receives the records in journal order.</param>
    /// <param name="token">Cancellation lifetime.</param>
    /// <returns>Next position to persist with the updated generation.</returns>
    /// <exception cref="InvalidDataException">Journal reset, truncation or invalid cursor.</exception>
    public (long JournalId, long Next) Replay((long JournalId, long Next) cursor, VisitRecord visit, CancellationToken token)
    {
        CheckpointRange? paused = null;
        return TryReplay(cursor, visit, token, ref paused) ?? throw new InvalidDataException("The NTFS journal no longer covers this index generation.");
    }

    /// <summary>Distinguishes journal discontinuity from malformed records so a publisher can rebuild safely.</summary>
    /// <param name="cursor">Last accepted checkpoint.</param>
    /// <param name="visit">Borrowed record consumer. Discard the whole result on discontinuity.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <param name="paused">Unpublished continuation consumed on entry and saved only on cancellation between whole blocks.</param>
    /// <returns>The retained checkpoint or null if a new baseline is required.</returns>
    internal (long JournalId, long Next)? TryReplay((long JournalId, long Next) cursor, VisitRecord visit, CancellationToken token, ref CheckpointRange? paused)
    {
        var resume = paused?.Next ?? cursor.Next;
        paused = null;
        try
        {
            return ReplayInterval(cursor, visit, token, ref resume);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (resume >= cursor.Next)
            {
                paused = (cursor, resume);
            }

            throw;
        }
    }

    /// <summary>Reads every MFT record without treating its reason flags as journal events.</summary>
    /// <param name="visit">Borrowed record consumer.</param>
    /// <param name="token">Scan lifetime.</param>
    internal void Baseline(VisitRecord visit, CancellationToken token)
    {
        Span<long> request = [0, 0, long.MaxValue];
        var unused = 0L;
        _ = Stream(Enumerate, request, long.MaxValue, visit, token, ref unused);
    }

    /// <summary>Checks the original lower bound even when a retry begins at a later block.</summary>
    /// <param name="cursor">Original committed checkpoint.</param>
    /// <param name="visit">Record consumer.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <param name="resume">Next whole block, invalidated during record application.</param>
    /// <returns>The new checkpoint or null for lost continuity.</returns>
    private (long JournalId, long Next)? ReplayInterval((long JournalId, long Next) cursor, VisitRecord visit, CancellationToken token, ref long resume)
    {
        var end = Position(token);
        if (cursor.JournalId != end.Id || cursor.Next < end.First || resume > end.Next)
        {
            return null;
        }

        if (resume == end.Next)
        {
            return (end.Id, resume);
        }

        const long VersionRange = 0x00020002;
        Span<long> request = [resume, uint.MaxValue, 0, 0, cursor.JournalId, VersionRange];
        if (Stream(Journal, request, end.Next, visit, token, ref resume) is not { } next)
        {
            return null;
        }

        var after = Position(token);
        return after.Id != end.Id || after.First > cursor.Next || after.Next < next ? null : (end.Id, next);
    }

    /// <summary>Reads the common journal header from Windows.</summary>
    /// <param name="token">Cancellation lifetime.</param>
    /// <returns>Current generation and readable range.</returns>
    /// <exception cref="InvalidDataException">Truncated journal header.</exception>
    private (long Id, long First, long Next) Position(CancellationToken token)
    {
        const int Fields = 16;
        const int Required = 4 * sizeof(long);
        const int LowestValid = 3;
        const int Watermark = 2;
        token.ThrowIfCancellationRequested();
        Span<long> values = stackalloc long[Fields];
        var output = MemoryMarshal.AsBytes(values);
        var count = _read(Query, [], output);
        token.ThrowIfCancellationRequested();
        if (count < Required || count > output.Length)
        {
            throw new InvalidDataException("Invalid NTFS journal header length.");
        }

        var first = Math.Max(values[1], values[LowestValid]);
        if (first < 0 || first > values[Watermark])
        {
            throw new InvalidDataException("Invalid NTFS journal range.");
        }

        return (values[0], first, values[Watermark]);
    }

    /// <summary>Distinguishes a trimmed journal entry from a failed volume read.</summary>
    /// <param name="control">Privileged or unprivileged journal operation.</param>
    /// <param name="request">Native cursor and filters.</param>
    /// <param name="block">Reusable output buffer.</param>
    /// <returns>Bytes read or null if Windows discarded this interval.</returns>
    private int? ReadJournal(uint control, ReadOnlySpan<byte> request, Span<byte> block)
    {
        const int JournalEntryDeleted = 1181;
        try
        {
            return _read(control, request, block);
        }
        catch (Win32Exception error) when (error.NativeErrorCode == JournalEntryDeleted)
        {
            return null;
        }
    }

    /// <summary>Advances strictly by native continuation records using one reusable block.</summary>
    /// <param name="control">MFT or journal operation.</param>
    /// <param name="request">Native request with cursor in its first field.</param>
    /// <param name="end">Lower bound for completion of journal replay.</param>
    /// <param name="visit">Borrowed record consumer.</param>
    /// <param name="token">Cancellation lifetime.</param>
    /// <param name="resume">Last fully applied block boundary. Partial blocks cannot be resumed.</param>
    /// <returns>Continuation position or null for a lost journal interval.</returns>
    /// <exception cref="InvalidDataException">The volume returned an incomplete sequence.</exception>
    private long? Stream(uint control, Span<long> request, long end, VisitRecord visit, CancellationToken token, ref long resume)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(Capacity);
        try
        {
            do
            {
                token.ThrowIfCancellationRequested();
                var input = MemoryMarshal.AsBytes(request);
                var block = buffer.AsSpan(0, Capacity);
                int count;
                if (control == Enumerate)
                {
                    count = _read(control, input, block);
                    if (count == 0)
                    {
                        break;
                    }
                }
                else if (ReadJournal(control, input, block) is { } size)
                {
                    count = size;
                }
                else
                {
                    return null;
                }

                if ((uint)count > (uint)block.Length)
                {
                    throw new InvalidDataException("Invalid NTFS read length.");
                }

                // An interrupted read has not changed the table. A visitor may have applied a prefix.
                token.ThrowIfCancellationRequested();
                resume = -1;
                var next = NtfsRecords.Visit(block[..count], visit, control == Journal ? request[0] : null, token);
                if (next <= request[0])
                {
                    throw new InvalidDataException("The NTFS cursor did not advance.");
                }

                request[0] = next;
                resume = next;
            }
            while (request[0] < end);

            return request[0];
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, true);
        }
    }
}
