// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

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

    /// <summary>Positions the reader at a verified page, rejecting conflicting good copies.</summary>
    /// <param name="stream">Bounded file opened without write sharing.</param>
    /// <param name="damaged">Whether only one copy survived.</param>
    /// <exception cref="InvalidDataException">No unambiguous record exists.</exception>
    private static void SelectPage(FileStream stream, out bool damaged)
    {
        Span<byte> bytes = stackalloc byte[MaximumBytes];
        var length = (int)stream.Length;
        stream.ReadExactly(bytes[..length]);
        var first = bytes[..PageBytes];
        var second = bytes[PageBytes..length];
        var primary = VerifyPage(first);
        var mirror = VerifyPage(second);
        damaged = primary != mirror;
        if (!damaged && (!primary || !first.SequenceEqual(second)))
        {
            throw new InvalidDataException("Recovery records are unreadable or disagree.");
        }

        stream.Position = primary ? 0 : PageBytes;
    }

    /// <summary>Computes the original per-surface marker position in either format.</summary>
    /// <param name="index">Zero-based taskbar ordinal.</param>
    /// <returns>Marker byte offset.</returns>
    private static int CompletionOffset(int index) => JournalHeaderBytes + ((index + 1) * JournalEntryBytes) - 1;

    /// <summary>Writes both copies before the single durable flush and no-overwrite publication.</summary>
    /// <param name="stream">Staging file.</param>
    /// <param name="owner">Exact owner lifetime.</param>
    /// <param name="windows">Captured taskbars.</param>
    private static void WritePages(FileStream stream, RecoveryOwner owner, IReadOnlyList<RecoveryWindowIdentity> windows)
    {
        using var page = new MemoryStream(PageBytes);
        WriteIntent(page, GuardedMagic, owner, windows);
        var bytes = page.GetBuffer().AsSpan();
        _ = SHA256.HashData(bytes[..PayloadBytes], bytes[PayloadBytes..]);
        stream.Write(bytes);
        stream.Write(bytes);
    }

    /// <summary>Serializes a bounded list without a mutable dependency on the original process.</summary>
    /// <param name="target">Destination buffer or staging stream.</param>
    /// <param name="magic">Journal schema.</param>
    /// <param name="owner">Exact owner lifetime.</param>
    /// <param name="windows">Captured taskbars.</param>
    private static void WriteIntent(Stream target, int magic, RecoveryOwner owner, IReadOnlyList<RecoveryWindowIdentity> windows)
    {
        using var writer = new BinaryWriter(target, Encoding.UTF8, true);
        writer.Write(magic);
        writer.Write(owner.ProcessId);
        writer.Write(owner.CreationTicks);
        writer.Write(owner.SessionId);
        writer.Write(windows.Count);
        foreach (var window in windows)
        {
            writer.Write(window.Handle);
            writer.Write(window.Explorer.ProcessId);
            writer.Write(window.Explorer.CreationTicks);
            writer.Write(window.Explorer.SessionId);
            writer.Write(window.Secondary);
            writer.Write(false);
        }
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
