// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace VeyloraRx.Ntfs;

/// <summary>One complete, client-authorized packed drive generation. Buffers belong to this generation.</summary>
/// <param name="serial">Source volume serial.</param>
/// <param name="cursor">Journal checkpoint represented by the complete generation.</param>
/// <param name="pages">Owned packed pages in search order.</param>
[System.Diagnostics.DebuggerDisplay("Serial = {Serial}, Pages = {Pages.Length}")]
public sealed class NtfsImage(uint serial, (long JournalId, long Next) cursor, byte[][] pages)
{
    /// <summary>Maximum accepted packed page size.</summary>
    internal const int PageLimit = 16 * 1024 * 1024;

    /// <summary>Maximum generation size across pages.</summary>
    internal const int TotalLimit = 48 * 1024 * 1024;

    /// <summary>Wire format VRP1.</summary>
    private const int Magic = 0x31505256;

    /// <summary>Complete transfer marker.</summary>
    private const int End = 0x454E4F44;

    /// <summary>Fixed header length in bytes.</summary>
    private const int Header = 28;

    /// <summary>Journal ID byte offset.</summary>
    private const int Journal = 8;

    /// <summary>Next USN byte offset.</summary>
    private const int Next = 16;

    /// <summary>Page count byte offset.</summary>
    private const int Count = 24;

    /// <summary>Gets the volume serial.</summary>
    public uint Serial { get; } = serial;

    /// <summary>Gets the validated cursor.</summary>
    public (long JournalId, long Next) Cursor { get; } = cursor;

    /// <summary>Gets the packed pages, which must remain unchanged after publication.</summary>
    public byte[][] Pages { get; } = pages;

    /// <summary>Reads a whole response before exposing any page.</summary>
    /// <param name="source">Authenticated response.</param>
    /// <param name="budget">Remaining client-side byte allowance.</param>
    /// <param name="token">Request lifetime.</param>
    /// <returns>Complete generation for subsequent drive and path validation.</returns>
    /// <exception cref="InvalidDataException">Unsupported or incomplete generation.</exception>
    public static async Task<NtfsImage> ReadAsync(Stream source, int budget, CancellationToken token)
    {
        var buffer = new byte[Header];
        await source.ReadExactlyAsync(buffer, token).ConfigureAwait(false);
        if (BinaryPrimitives.ReadInt32LittleEndian(buffer) != Magic)
        {
            throw new InvalidDataException("Unsupported NTFS generation.");
        }

        var serial = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(sizeof(int)));
        var id = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(Journal));
        var next = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(Next));
        var count = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(Count));
        Validate(serial, next, count);
        var pages = new byte[count][];
        var remaining = Math.Min(budget, TotalLimit);
        var word = buffer.AsMemory(0, sizeof(int));
        for (var index = 0; index < count; index++)
        {
            await source.ReadExactlyAsync(word, token).ConfigureAwait(false);
            var size = BinaryPrimitives.ReadInt32LittleEndian(buffer);
            remaining = Reserve(remaining, size);
            var page = GC.AllocateUninitializedArray<byte>(size);
            await source.ReadExactlyAsync(page, token).ConfigureAwait(false);
            pages[index] = page;
        }

        await source.ReadExactlyAsync(word, token).ConfigureAwait(false);
        if (BinaryPrimitives.ReadInt32LittleEndian(buffer) != End)
        {
            throw new InvalidDataException("Missing NTFS generation terminator.");
        }

        return new(serial, (id, next), pages);
    }

    /// <summary>Rejects invalid metadata before allocating page references.</summary>
    /// <param name="serial">Drive identity.</param>
    /// <param name="next">Next journal position.</param>
    /// <param name="count">Page count.</param>
    /// <exception cref="InvalidDataException">Invalid identity, cursor or page count.</exception>
    internal static void Validate(uint serial, long next, int count)
    {
        const int MaximumPages = 4_096;
        if (serial == 0 || next < 0 || count is < 0 or > MaximumPages)
        {
            throw new InvalidDataException("Invalid NTFS generation header.");
        }
    }

    /// <summary>Checks the byte budget before any page allocation.</summary>
    /// <param name="remaining">Current allowance.</param>
    /// <param name="size">Requested bytes.</param>
    /// <returns>Remaining capacity.</returns>
    /// <exception cref="InvalidDataException">Page does not fit the generation.</exception>
    internal static int Reserve(int remaining, int size)
    {
        if (size is <= 0 or > PageLimit || size > remaining)
        {
            throw new InvalidDataException("NTFS page exceeds the transfer budget.");
        }

        return remaining - size;
    }

    /// <summary>Sends packed buffers directly without a second full-size copy.</summary>
    /// <param name="target">Private response connection.</param>
    /// <param name="token">Request lifetime.</param>
    /// <returns>Completion after the final marker.</returns>
    internal async Task WriteAsync(Stream target, CancellationToken token)
    {
        Validate(Serial, Cursor.Next, Pages.Length);
        var remaining = TotalLimit;
        foreach (var page in Pages)
        {
            remaining = Reserve(remaining, page.Length);
        }

        var buffer = new byte[Header];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(sizeof(int)), Serial);
        BinaryPrimitives.WriteInt64LittleEndian(buffer.AsSpan(Journal), Cursor.JournalId);
        BinaryPrimitives.WriteInt64LittleEndian(buffer.AsSpan(Next), Cursor.Next);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(Count), Pages.Length);
        await target.WriteAsync(buffer, token).ConfigureAwait(false);
        var word = buffer.AsMemory(0, sizeof(int));
        foreach (var page in Pages)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer, page.Length);
            await target.WriteAsync(word, token).ConfigureAwait(false);
            await target.WriteAsync(page, token).ConfigureAwait(false);
        }

        BinaryPrimitives.WriteInt32LittleEndian(buffer, End);
        await target.WriteAsync(word, token).ConfigureAwait(false);
    }
}
