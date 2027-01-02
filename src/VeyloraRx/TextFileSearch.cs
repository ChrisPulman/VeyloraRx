// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace VeyloraRx;

/// <summary>Searches local text without retaining file contents or recalling cloud placeholders.</summary>
internal static class TextFileSearch
{
    /// <summary>Encoded bytes read per cancellation checkpoint.</summary>
    private const int Block = 4096;

    /// <summary>Availability flags whose contents must not be opened by search.</summary>
    private const FileAttributes Unavailable = FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x440000;

    /// <summary>Strict UTF-8 decoder shared by independent readers.</summary>
    private static readonly UTF8Encoding Utf8 = new(true, true);

    /// <summary>Byte order marks checked longest first because UTF-16 and UTF-32 share a prefix.</summary>
    private static readonly Encoding[] Marked = [Encoding.UTF32, new UTF32Encoding(true, true), Encoding.Unicode, Encoding.BigEndianUnicode, Utf8];

    /// <summary>Reports whether available text contains a case-insensitive literal.</summary>
    /// <param name="path">The candidate file.</param>
    /// <param name="term">The literal text to find.</param>
    /// <param name="token">The current query lifetime.</param>
    /// <returns>Whether the literal was found in readable local text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Contains(string path, string term, CancellationToken token) => Contains(path, term, static () => false, token);

    /// <summary>Searches until a literal matches or a newer query supersedes the read.</summary>
    /// <param name="path">The candidate file.</param>
    /// <param name="term">The literal text to find.</param>
    /// <param name="obsolete">Reports whether a newer query has replaced this request.</param>
    /// <param name="token">The current query lifetime.</param>
    /// <returns>Whether the literal was found in readable local text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Contains(string path, string term, Func<bool> obsolete, CancellationToken token) =>
        ContainsAll(path, [term], obsolete, token);

    /// <summary>Checks all literals in a single pass over a local file.</summary>
    /// <param name="path">Candidate file.</param>
    /// <param name="terms">Required case-insensitive literals.</param>
    /// <param name="obsolete">Reports supersession.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Whether each literal occurred before EOF.</returns>
    internal static bool ContainsAll(string path, ReadOnlySpan<string> terms, Func<bool> obsolete, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var longest = 0;
        foreach (var term in terms)
        {
            if (term.Length == 0)
            {
                return false;
            }

            longest = Math.Max(longest, term.Length);
        }

        try
        {
            if (terms.IsEmpty || !Current(obsolete, token) || (File.GetAttributes(path) & Unavailable) != 0 || !Current(obsolete, token))
            {
                return false;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            return Find(stream, terms, longest, obsolete, token);
        }
        catch (Exception error) when (DriveCatalog.Recoverable(error))
        {
            return false;
        }
    }

    /// <summary>Preserves only the overlap needed to match across decoded chunks.</summary>
    /// <param name="stream">Unbuffered file stream.</param>
    /// <param name="terms">Required literals.</param>
    /// <param name="longest">Maximum literal length.</param>
    /// <param name="obsolete">Reports supersession.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Whether the file contains all requested text.</returns>
    internal static bool Find(Stream stream, ReadOnlySpan<string> terms, int longest, Func<bool> obsolete, CancellationToken token)
    {
        if (!Current(obsolete, token))
        {
            return false;
        }

        const int StackLimit = 128;
        Span<bool> found = terms.Length <= StackLimit ? stackalloc bool[terms.Length] : new bool[terms.Length];
        found.Clear();
        return Scan(stream, terms, longest, found, obsolete, token);
    }

    /// <summary>Decodes successive windows and tracks the remaining literals.</summary>
    /// <param name="stream">Source stream.</param>
    /// <param name="terms">Required literals.</param>
    /// <param name="longest">Maximum literal length.</param>
    /// <param name="found">Per-term matches across all windows.</param>
    /// <param name="obsolete">Reports supersession.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Whether every literal matched.</returns>
    private static bool Scan(Stream stream, ReadOnlySpan<string> terms, int longest, Span<bool> found, Func<bool> obsolete, CancellationToken token)
    {
        const int SurrogatePair = 2;
        var remaining = terms.Length;
        var buffer = ArrayPool<char>.Shared.Rent(checked(Block + longest + SurrogatePair));
        Span<byte> first = stackalloc byte[Block];
        byte[]? bytes = null;
        try
        {
            scoped ReadOnlySpan<byte> pending = default;
            Decoder? decoder = null;
            var retained = 0;
            do
            {
                if (pending.IsEmpty)
                {
                    var destination = decoder is null ? first : ReadWindow(ref bytes);
                    var length = Fill(stream, destination, obsolete, token);
                    if (length < 0)
                    {
                        return false;
                    }

                    pending = destination[..length];
                }

                var read = Math.Min(Block, pending.Length);
                var source = pending[..read];
                pending = pending[read..];
                decoder ??= StartDecoder(ref source);
                var written = decoder.GetChars(source, buffer.AsSpan(retained), read < Block);
                var text = buffer.AsSpan(0, retained + written);
                if (text.Contains('\0'))
                {
                    return false;
                }

                remaining -= MarkMatches(text, terms, found);
                if (remaining == 0 || read < Block)
                {
                    return remaining == 0;
                }

                retained = Math.Min(longest - 1, text.Length);
                text[^retained..].CopyTo(buffer);
            }
            while (Current(obsolete, token));

            return false;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer, true);
            if (bytes is not null)
            {
                ArrayPool<byte>.Shared.Return(bytes, true);
            }
        }
    }

    /// <summary>Checks query lifetime before issuing more I/O or consuming a completed read.</summary>
    /// <param name="obsolete">Reports supersession.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Whether the current query can continue.</returns>
    private static bool Current(Func<bool> obsolete, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var replaced = obsolete();
        token.ThrowIfCancellationRequested();
        return !replaced;
    }

    /// <summary>Fills a decode window without treating short reads as end of file.</summary>
    /// <param name="stream">Unbuffered source.</param>
    /// <param name="destination">Initial block or read-ahead buffer.</param>
    /// <param name="obsolete">Reports supersession.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Bytes available, or minus one when superseded.</returns>
    private static int Fill(Stream stream, Span<byte> destination, Func<bool> obsolete, CancellationToken token)
    {
        var total = 0;
        while (total < destination.Length)
        {
            var read = stream.Read(destination[total..]);
            if (!Current(obsolete, token))
            {
                return -1;
            }

            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    /// <summary>Chooses one decoder for the file and excludes its byte order mark from search.</summary>
    /// <param name="bytes">First read, advanced to the first text byte.</param>
    /// <returns>Stateful decoder for split Unicode scalars.</returns>
    private static Decoder StartDecoder(ref ReadOnlySpan<byte> bytes)
    {
        foreach (var encoding in Marked)
        {
            if (!bytes.StartsWith(encoding.Preamble))
            {
                continue;
            }

            bytes = bytes[encoding.Preamble.Length..];
            return encoding.GetDecoder();
        }

        return Utf8.GetDecoder();
    }

    /// <summary>Rents read-ahead space only after a full first block without a conclusive result.</summary>
    /// <param name="bytes">Buffer retained until this file search ends.</param>
    /// <returns>Bounded read destination.</returns>
    private static Span<byte> ReadWindow(ref byte[]? bytes)
    {
        const int ReadAhead = 32 * 1024;
        bytes ??= ArrayPool<byte>.Shared.Rent(ReadAhead);
        return bytes.AsSpan(0, ReadAhead);
    }

    /// <summary>Skips terms already satisfied by an earlier block.</summary>
    /// <param name="text">Overlap and decoded block.</param>
    /// <param name="terms">Case-insensitive literals.</param>
    /// <param name="found">Per-file match flags.</param>
    /// <returns>Number of newly matched terms.</returns>
    private static int MarkMatches(ReadOnlySpan<char> text, ReadOnlySpan<string> terms, Span<bool> found)
    {
        var matches = 0;
        for (var i = 0; i < terms.Length; i++)
        {
            if (found[i] || !text.Contains(terms[i], StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            found[i] = true;
            matches++;
        }

        return matches;
    }
}
