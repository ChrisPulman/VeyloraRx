// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace VeyloraRx.Recovery;

/// <summary>Independent intent records for recovery after losing both peers.</summary>
public sealed partial class RecoveryJournal
{
    /// <summary>Distinguishes guarded journals from the original single-record format.</summary>
    private const int GuardedMagic = 0x46525832;

    /// <summary>Each copy occupies a separate aligned region of the same atomic file.</summary>
    private const int PageBytes = MaximumBytes / 2;

    /// <summary>Fixed-size identity data followed by its digest.</summary>
    private const int PayloadBytes = PageBytes - SHA256.HashSizeInBytes;

    /// <summary>Checks a complete record, ignoring only the value of valid mutable completion markers.</summary>
    /// <param name="page">One candidate read into private scratch space.</param>
    /// <returns>Whether the immutable intent has a valid checksum.</returns>
    private static bool VerifyPage(Span<byte> page)
    {
        if (page.Length != PageBytes)
        {
            return false;
        }

        for (var index = 0; index < RecoveryConstants.MaximumTaskbars; index++)
        {
            ref var flag = ref page[CompletionOffset(index)];
            if (flag > 1)
            {
                return false;
            }

            flag = 0;
        }

        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(page[..PayloadBytes], digest);
        return CryptographicOperations.FixedTimeEquals(digest, page[PayloadBytes..]);
    }

    /// <summary>Selects a verified page, rejecting conflicting good copies.</summary>
    /// <param name="bytes">Bounded private copy of the file.</param>
    /// <param name="damaged">Whether only one copy survived.</param>
    /// <returns>The verified page with normalized completion markers.</returns>
    /// <exception cref="InvalidDataException">No unambiguous record exists.</exception>
    private static ReadOnlySpan<byte> SelectPage(Span<byte> bytes, out bool damaged)
    {
        var first = bytes[..PageBytes];
        var second = bytes[PageBytes..];
        var primary = VerifyPage(first);
        var mirror = VerifyPage(second);
        damaged = primary != mirror;
        if (!damaged && (!primary || !first.SequenceEqual(second)))
        {
            throw new InvalidDataException("Recovery records are unreadable or disagree.");
        }

        return primary ? first : second;
    }

    /// <summary>Computes the original per-surface marker position in either format.</summary>
    /// <param name="index">Zero-based taskbar ordinal.</param>
    /// <returns>Marker byte offset.</returns>
    private static int CompletionOffset(int index) => JournalHeaderBytes + ((index + 1) * JournalEntryBytes) - 1;

    /// <summary>Serializes both formats with the same little-endian field layout.</summary>
    /// <param name="bytes">Private scratch buffer for both copies.</param>
    /// <param name="owner">Exact owner lifetime.</param>
    /// <param name="windows">Captured taskbars.</param>
    /// <param name="count">Bounded number of surfaces.</param>
    /// <param name="guarded">Whether to include a digest and mirror.</param>
    /// <returns>The encoded length or zero for an invalid surface.</returns>
    private static int EncodeIntent(Span<byte> bytes, RecoveryOwner owner, IReadOnlyList<RecoveryWindowIdentity> windows, int count, bool guarded)
    {
        bytes.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(bytes, guarded ? GuardedMagic : Magic);
        WriteOwner(bytes[sizeof(int)..], owner);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[CountOffset..], count);
        for (var index = 0; index < count; index++)
        {
            var window = windows[index];
            if (!ValidWindow(window) || window.Explorer.SessionId != owner.SessionId)
            {
                return 0;
            }

            var entry = bytes.Slice(JournalHeaderBytes + (index * JournalEntryBytes), JournalEntryBytes);
            BinaryPrimitives.WriteInt64LittleEndian(entry, window.Handle);
            WriteOwner(entry[sizeof(long)..], window.Explorer);
            entry[RoleOffset] = window.Secondary ? (byte)1 : (byte)0;
        }

        if (guarded)
        {
            _ = SHA256.HashData(bytes[..PayloadBytes], bytes[PayloadBytes..PageBytes]);
            bytes[..PageBytes].CopyTo(bytes[PageBytes..]);
            return MaximumBytes;
        }

        return JournalHeaderBytes + (count * JournalEntryBytes);
    }

    /// <summary>Encodes a process lifetime identically for the host and Explorer.</summary>
    /// <param name="bytes">Destination starting at the process identifier.</param>
    /// <param name="owner">Exact process identity.</param>
    private static void WriteOwner(Span<byte> bytes, RecoveryOwner owner)
    {
        BinaryPrimitives.WriteInt32LittleEndian(bytes, owner.ProcessId);
        BinaryPrimitives.WriteInt64LittleEndian(bytes[sizeof(int)..], owner.CreationTicks);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[SessionOffset..], owner.SessionId);
    }

    /// <summary>Live peers retain their independent snapshot and never accept degraded disk evidence.</summary>
    /// <param name="live">Whether the peer is authorized to revoke a live host.</param>
    /// <param name="damaged">Whether a single intact copy remains.</param>
    /// <returns>The recorded owner and surfaces, if any.</returns>
    /// <exception cref="InvalidDataException">A live transaction requires both records.</exception>
    private (RecoveryOwner Owner, RecoveryWindowIdentity[] Windows)? ReadForReplay(bool live, out bool damaged)
    {
        var entry = Read(out damaged, out _);
        if (damaged && live)
        {
            throw new InvalidDataException("The live guard journal lost a recovery record.");
        }

        return entry;
    }
}
