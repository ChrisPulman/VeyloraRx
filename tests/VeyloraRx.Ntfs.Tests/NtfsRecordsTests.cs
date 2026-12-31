// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks bounded journal parsing and borrowed filenames.</summary>
public sealed class NtfsRecordsTests
{
    /// <summary>Named fixture value.</summary>
    private const long Cursor = 123;

    /// <summary>Named fixture value.</summary>
    private const ulong FileReference = 11;

    /// <summary>Named fixture value.</summary>
    private const ulong ParentReference = 22;

    /// <summary>Named fixture value.</summary>
    private const long Sequence = 33;

    /// <summary>Named fixture value.</summary>
    private const uint ReasonFlags = 44;

    /// <summary>Named fixture value.</summary>
    private const ushort Pair = 2;

    /// <summary>Continuation prefix bytes.</summary>
    private const int Prefix = sizeof(long);

    /// <summary>Aligned record size for two character names.</summary>
    private const int RecordSize = 64;

    /// <summary>Filename range fields in the record.</summary>
    private const int NameLength = 56;

    /// <summary>Filename offset field in the record.</summary>
    private const int NameOffset = 58;

    /// <summary>Fixed record header.</summary>
    private const int Header = 60;

    /// <summary>Validates all delivered fields and redacted records.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsNtfsFields()
    {
        var block = Record();
        var calls = 0;
        var captured = string.Empty;
        ulong file = 0;
        ulong parent = 0;
        long usn = 0;
        uint reason = 0;
        FileAttributes attributes = 0;
        void Visit(ulong f, ulong p, long u, uint r, FileAttributes a, ReadOnlySpan<char> name)
        {
            calls++;
            file = f;
            parent = p;
            usn = u;
            reason = r;
            attributes = a;
            captured = name.ToString();
        }

        await Assert.That(NtfsRecords.Visit(block, Visit, CancellationToken.None)).IsEqualTo(Cursor);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(file).IsEqualTo(FileReference);
        await Assert.That(parent).IsEqualTo(ParentReference);
        await Assert.That(usn).IsEqualTo(Sequence);
        await Assert.That(reason).IsEqualTo(ReasonFlags);
        await Assert.That(attributes).IsEqualTo(FileAttributes.Archive);
        await Assert.That(captured).IsEqualTo("ab");
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(Prefix + NameLength), 0);
        _ = NtfsRecords.Visit(block, Visit, CancellationToken.None);
        await Assert.That(captured).IsEqualTo(string.Empty);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(Prefix + NameOffset), 0);
        _ = NtfsRecords.Visit(block, Visit, CancellationToken.None);
        await Assert.That(captured).IsEqualTo(string.Empty);
        var pair = new byte[Prefix + (RecordSize * Pair)];
        block.CopyTo(pair, 0);
        block.AsSpan(Prefix).CopyTo(pair.AsSpan(Prefix + RecordSize));
        calls = 0;
        _ = NtfsRecords.Visit(pair, Visit, CancellationToken.None);
        await Assert.That(calls).IsEqualTo(Pair);
    }

    /// <summary>Rejects truncated, unaligned, unsupported and out of range records.</summary>
    /// <param name="offset">Record field byte offset, or negative for a truncated block.</param>
    /// <param name="value">Malformed field value or truncated block length.</param>
    /// <param name="wide">Whether the field is four bytes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-1, 0, false)]
    [Arguments(-1, Prefix + Header - 1, false)]
    [Arguments(0, 0, true)]
    [Arguments(0, -1, true)]
    [Arguments(0, RecordSize - 1, true)]
    [Arguments(sizeof(uint), 3, false)]
    [Arguments(NameOffset, 0, false)]
    [Arguments(NameOffset, Header + 1, false)]
    [Arguments(NameLength, 1, false)]
    [Arguments(NameLength, ushort.MaxValue - 1, false)]
    [Arguments(NameOffset, RecordSize + Pair, false)]
    public async Task RejectsNtfsRecord(int offset, int value, bool wide)
    {
        var block = offset < 0 ? new byte[value] : Record();
        if (offset >= 0)
        {
            if (wide)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(Prefix + offset), unchecked((uint)value));
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(Prefix + offset), (ushort)value);
            }
        }

        await Assert.That(() => NtfsRecords.Visit(block, Ignore, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Checks empty batches, required callbacks and cancellation between records.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NtfsCancellation()
    {
        await Assert.That(NtfsRecords.Visit(new byte[Prefix], Ignore, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(static () => NtfsRecords.Visit([], null!, CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(() => NtfsRecords.Visit(Record(), Ignore, cancelled.Token)).Throws<OperationCanceledException>();
        using var lifetime = new CancellationTokenSource();
        var block = new byte[Prefix + (RecordSize * Pair)];
        Record().CopyTo(block, 0);
        Record().AsSpan(Prefix).CopyTo(block.AsSpan(Prefix + RecordSize));
        void Cancel(ulong f, ulong p, long u, uint r, FileAttributes a, ReadOnlySpan<char> n)
        {
            Ignore(f, p, u, r, a, n);
            lifetime.Cancel();
        }
        await Assert.That(() => NtfsRecords.Visit(block, Cancel, lifetime.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Creates a documented native record with distinctive field values.</summary>
    /// <returns>Owned journal block.</returns>
    private static byte[] Record()
    {
        const int Parent = 16;
        const int Usn = 24;
        const int Reason = 40;
        const int Attributes = 52;
        var block = new byte[Prefix + RecordSize];
        BinaryPrimitives.WriteInt64LittleEndian(block, Cursor);
        var record = block.AsSpan(Prefix);
        BinaryPrimitives.WriteUInt32LittleEndian(record, RecordSize);
        BinaryPrimitives.WriteUInt16LittleEndian(record[sizeof(uint)..], Pair);
        BinaryPrimitives.WriteUInt64LittleEndian(record[Prefix..], FileReference);
        BinaryPrimitives.WriteUInt64LittleEndian(record[Parent..], ParentReference);
        BinaryPrimitives.WriteInt64LittleEndian(record[Usn..], Sequence);
        BinaryPrimitives.WriteUInt32LittleEndian(record[Reason..], ReasonFlags);
        BinaryPrimitives.WriteUInt32LittleEndian(record[Attributes..], (uint)FileAttributes.Archive);
        BinaryPrimitives.WriteUInt16LittleEndian(record[NameLength..], sizeof(char) * Pair);
        BinaryPrimitives.WriteUInt16LittleEndian(record[NameOffset..], Header);
        "ab".AsSpan().CopyTo(MemoryMarshal.Cast<byte, char>(record[Header..]));
        return block;
    }

    /// <summary>Accepts a borrowed record without retaining any data.</summary>
    /// <param name="file">File reference.</param>
    /// <param name="parent">Parent reference.</param>
    /// <param name="usn">Sequence number.</param>
    /// <param name="reason">Change flags.</param>
    /// <param name="attributes">File flags.</param>
    /// <param name="name">Borrowed name.</param>
    private static void Ignore(ulong file, ulong parent, long usn, uint reason, FileAttributes attributes, ReadOnlySpan<char> name)
    {
        // The malformed-input tests deliberately discard every callback field.
        _ = file;
        _ = parent;
        _ = usn;
        _ = reason;
        _ = attributes;
        _ = name;
    }
}
