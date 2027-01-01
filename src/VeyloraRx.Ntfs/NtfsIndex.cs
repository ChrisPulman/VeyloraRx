// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using Candidate = (ulong Parent, string Name, ulong Reference);
using CheckBatch = System.Func<ulong, System.ReadOnlySpan<char>, System.ReadOnlySpan<(string Name, ulong Reference)>, System.Span<uint>, ulong>;
using Entry = (ulong Parent, long Usn, System.IO.FileAttributes Attributes, string Name, bool SingleName);
using Position = (long JournalId, long Next);
using Sibling = (string Name, ulong Reference);

namespace VeyloraRx.Ntfs;

/// <summary>Single-worker file-reference table bound to one open NTFS volume. Never publish raw entries.</summary>
/// <param name="feed">Read-only volume feed.</param>
/// <param name="root">Full file reference of the volume root.</param>
[System.Diagnostics.DebuggerDisplay("Entries = {_entries.Count}, Position = {_position}")]
public sealed partial class NtfsIndex(NtfsFeed feed, ulong root)
{
    /// <summary>Maximum character budget across retained names.</summary>
    private const int CharacterLimit = 32 * 1024 * 1024;

    /// <summary>Hidden, system, offline, recall and redirect entries are excluded from primary candidates.</summary>
    private const FileAttributes Excluded = FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline | FileAttributes.ReparsePoint | (FileAttributes)0x00440000;

    /// <summary>One primary name per full NTFS reference, including sequence bits.</summary>
    private readonly Dictionary<ulong, Entry> _entries = [];

    /// <summary>Renames whose destination has not yet been observed.</summary>
    private readonly HashSet<ulong> _moving = [];

    /// <summary>One replay callback for the lifetime of the table, including idle polls.</summary>
    private Action<ulong, ulong, long, uint, FileAttributes, ReadOnlySpan<char>>? _apply;

    /// <summary>Exclusive position of a successfully reconciled generation.</summary>
    private Position? _position;

    /// <summary>Unpublished replay progress. Keep the original lower bound for wrap detection.</summary>
    private (Position Start, long Next)? _paused;

    /// <summary>Sum of retained name lengths.</summary>
    private int _characters;

    /// <summary>Marks a hard-link mutation requiring a fresh primary-name table.</summary>
    private bool _linksChanged;

    /// <summary>Gets the maximum retained record count.</summary>
    internal int MaximumEntries { get; init; } = 2_000_000;

    /// <summary>Gets the maximum retained UTF-16 character count.</summary>
    internal int MaximumCharacters { get; init; } = CharacterLimit;

    /// <summary>Captures an initial baseline or advances the last successfully committed table.</summary>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Exclusive journal checkpoint for the table.</returns>
    /// <exception cref="InvalidDataException">Replay was incomplete or inconsistent.</exception>
    public Position Refresh(CancellationToken token) =>
        TryRefresh(false, token) ?? throw new InvalidDataException("Incomplete NTFS journal interval.");

    /// <summary>Allows one catch-up for a split rename and one clean baseline for a lost warm generation.</summary>
    /// <param name="token">Original authenticated request deadline.</param>
    /// <returns>Checkpoint of a complete reference table ready for authorization.</returns>
    /// <exception cref="InvalidDataException">The new baseline also lost continuity.</exception>
    internal Position RefreshForPublication(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var warm = _position.HasValue || _paused.HasValue;
        if (TryRefresh(true, token) is { } end)
        {
            return end;
        }

        return warm ? Refresh(token) : throw new InvalidDataException("Unstable NTFS baseline.");
    }

    /// <summary>Checks siblings in bounded windows and stages verified names in original table order.</summary>
    /// <param name="check">Returns the mask of permitted files and their link counts.</param>
    /// <param name="stage">Receives authorized names in publication order.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Checkpoint of the visited table.</returns>
    /// <exception cref="InvalidOperationException">No complete generation is available.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Position Visit(CheckBatch check, Action<ReadOnlySpan<char>, string, ulong, uint> stage, CancellationToken token) =>
        Visit(check, stage, null, token);

    /// <summary>Resolves directory names backwards without creating a full path per entry.</summary>
    /// <param name="parent">Immediate parent reference.</param>
    /// <param name="storage">Reusable path storage.</param>
    /// <returns>Offset of the rooted directory or minus one for a filtered subtree.</returns>
    /// <exception cref="InvalidDataException">An ancestor is missing, cyclic or too long.</exception>
    internal int DirectoryStart(ulong parent, Span<char> storage)
    {
        var start = storage.Length - 1;
        storage[start] = '\\';
        while (parent != root)
        {
            if (!_entries.TryGetValue(parent, out var entry) || (entry.Attributes & FileAttributes.Directory) == 0 || entry.Name.Length >= start)
            {
                throw new InvalidDataException("Invalid NTFS parent chain.");
            }

            if ((entry.Attributes & Excluded) != 0)
            {
                return -1;
            }

            start -= entry.Name.Length;
            entry.Name.CopyTo(storage[start..]);
            start--;
            storage[start] = '\\';
            parent = entry.Parent;
        }

        return start;
    }

    /// <summary>Offers rejected file references for independent alias discovery.</summary>
    /// <param name="check">Per-user verifier.</param>
    /// <param name="stage">Authorized primary name consumer.</param>
    /// <param name="rejected">Optional consumer of references only.</param>
    /// <param name="token">Request lifetime.</param>
    /// <returns>Validated table position.</returns>
    /// <exception cref="InvalidOperationException">No complete index is available.</exception>
    private Position Visit(CheckBatch check, Action<ReadOnlySpan<char>, string, ulong, uint> stage, Action<ulong>? rejected, CancellationToken token)
    {
        const int Capacity = 32_767;
        var position = _position ?? throw new InvalidOperationException("No complete NTFS index.");
        var buffer = ArrayPool<char>.Shared.Rent(Capacity);
        var candidates = ArrayPool<Candidate>.Shared.Rent(NtfsAccess.MaskBits);
        var siblings = ArrayPool<Sibling>.Shared.Rent(NtfsAccess.MaskBits);
        try
        {
            const int LongRun = 8;
            var count = 0;
            var run = 0;
            foreach (var (reference, entry) in _entries)
            {
                token.ThrowIfCancellationRequested();
                if ((entry.Attributes & (Excluded | FileAttributes.Directory)) != 0)
                {
                    continue;
                }

                // Finish a long sibling run before a different parent can split the next run.
                if (count != 0 && candidates[count - 1].Parent != entry.Parent)
                {
                    if (run >= LongRun)
                    {
                        Flush(candidates.AsSpan(0, count), siblings, buffer.AsSpan(0, Capacity), check, stage, rejected, token);
                        count = 0;
                    }

                    run = 0;
                }

                run++;
                candidates[count] = (entry.Parent, entry.Name, reference);
                count++;
                if (count != NtfsAccess.MaskBits)
                {
                    continue;
                }

                Flush(candidates.AsSpan(0, count), siblings, buffer.AsSpan(0, Capacity), check, stage, rejected, token);
                count = 0;
                run = 0;
            }

            if (count != 0)
            {
                Flush(candidates.AsSpan(0, count), siblings, buffer.AsSpan(0, Capacity), check, stage, rejected, token);
            }

            return position;
        }
        finally
        {
            ArrayPool<Sibling>.Shared.Return(siblings, true);
            ArrayPool<Candidate>.Shared.Return(candidates, true);
            ArrayPool<char>.Shared.Return(buffer, true);
        }
    }

    /// <summary>Invalidates partially replayed state before the first mutation.</summary>
    /// <param name="followRename">Whether a second interval may complete a pending rename.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Validated position or null when a full scan is needed.</returns>
    private Position? TryRefresh(bool followRename, CancellationToken token)
    {
        var previous = _position ?? _paused?.Start;
        _position = null;
        token.ThrowIfCancellationRequested();
        if (previous is null)
        {
            _entries.Clear();
            _moving.Clear();
            _characters = 0;
            previous = feed.Checkpoint(token);
            feed.Baseline(Baseline, token);
        }

        var end = Advance(previous.Value, token);
        if (followRename && end is { } boundary && _moving.Count != 0)
        {
            end = Advance(boundary, token);
        }

        token.ThrowIfCancellationRequested();
        _position = _moving.Count == 0 ? end : null;
        return _position;
    }

    /// <summary>Advances through a validated interval unless hard links changed.</summary>
    /// <param name="start">Exclusive boundary from the preceding interval.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>The retained cursor or null for an ambiguous name set.</returns>
    private Position? Advance(Position start, CancellationToken token)
    {
        _linksChanged = false;
        try
        {
            var end = feed.TryReplay(start, _apply ??= Change, token, ref _paused);
            return _linksChanged ? null : end;
        }
        finally
        {
            if (_linksChanged)
            {
                _paused = null;
            }
        }
    }

    /// <summary>Stages only accepted candidates in original order.</summary>
    /// <param name="window">Candidates in table order.</param>
    /// <param name="siblings">Reusable batch storage.</param>
    /// <param name="storage">Directory scratch buffer.</param>
    /// <param name="check">Per-user verifier.</param>
    /// <param name="stage">Authorized output.</param>
    /// <param name="rejected">Optional consumer of references only.</param>
    /// <param name="token">Worker lifetime.</param>
    private void Flush(
        ReadOnlySpan<Candidate> window,
        Span<Sibling> siblings,
        Span<char> storage,
        CheckBatch check,
        Action<ReadOnlySpan<char>, string, ulong, uint> stage,
        Action<ulong>? rejected,
        CancellationToken token)
    {
        Span<uint> links = stackalloc uint[NtfsAccess.MaskBits];
        var accepted = CheckWindow(window, siblings, storage, links, check);
        if (rejected is not null)
        {
            var remaining = ~accepted & (ulong.MaxValue >> (NtfsAccess.MaskBits - window.Length));
            while (remaining != 0)
            {
                token.ThrowIfCancellationRequested();
                rejected(window[System.Numerics.BitOperations.TrailingZeroCount(remaining)].Reference);
                remaining &= remaining - 1;
            }
        }

        while (accepted != 0)
        {
            token.ThrowIfCancellationRequested();
            var slot = System.Numerics.BitOperations.TrailingZeroCount(accepted);
            ref readonly var item = ref window[slot];
            var start = DirectoryStart(item.Parent, storage);
            stage(storage[start..], item.Name, item.Reference, links[slot]);
            accepted &= accepted - 1;
        }
    }

    /// <summary>Maps each sibling mask and link count back to the original positions.</summary>
    /// <param name="window">Candidates from the table.</param>
    /// <param name="siblings">Reusable space for one parent.</param>
    /// <param name="storage">Directory path scratch space.</param>
    /// <param name="links">Verified link counts by original slot.</param>
    /// <param name="check">Per-user authorization boundary.</param>
    /// <returns>Mask in table order.</returns>
    private ulong CheckWindow(ReadOnlySpan<Candidate> window, Span<Sibling> siblings, Span<char> storage, Span<uint> links, CheckBatch check)
    {
        Span<int> slots = stackalloc int[NtfsAccess.MaskBits];
        Span<uint> counts = stackalloc uint[NtfsAccess.MaskBits];
        ulong accepted = 0;
        var remaining = ulong.MaxValue >> (NtfsAccess.MaskBits - window.Length);
        while (remaining != 0)
        {
            var parent = window[System.Numerics.BitOperations.TrailingZeroCount(remaining)].Parent;
            var count = 0;
            for (var scan = remaining; scan != 0; scan &= scan - 1)
            {
                var slot = System.Numerics.BitOperations.TrailingZeroCount(scan);
                ref readonly var item = ref window[slot];
                if (item.Parent != parent)
                {
                    continue;
                }

                remaining &= ~(1UL << slot);
                slots[count] = slot;
                siblings[count] = (item.Name, item.Reference);
                count++;
            }

            var start = DirectoryStart(parent, storage);
            if (start < 0)
            {
                continue;
            }

            var mask = check(parent, storage[start..], siblings[..count], counts[..count]);
            while (mask != 0)
            {
                var index = System.Numerics.BitOperations.TrailingZeroCount(mask);
                var slot = slots[index];
                links[slot] = counts[index];
                accepted |= 1UL << slot;
                mask &= mask - 1;
            }
        }

        return accepted;
    }

    /// <summary>Retains a baseline entry regardless of historical reason flags.</summary>
    /// <param name="file">Full file reference.</param>
    /// <param name="parent">Containing directory.</param>
    /// <param name="usn">Last recorded change.</param>
    /// <param name="_">Historical reasons.</param>
    /// <param name="attributes">File flags.</param>
    /// <param name="name">Borrowed leaf name.</param>
    private void Baseline(ulong file, ulong parent, long usn, uint _, FileAttributes attributes, ReadOnlySpan<char> name)
    {
        if (file != root)
        {
            Store(file, parent, usn, attributes, name);
        }
    }

    /// <summary>Applies ordered journal changes without rolling a newer baseline entry backwards.</summary>
    /// <param name="file">Full file reference.</param>
    /// <param name="parent">Containing directory.</param>
    /// <param name="usn">Journal position.</param>
    /// <param name="reason">Accumulated change flags.</param>
    /// <param name="attributes">File flags.</param>
    /// <param name="name">Borrowed leaf name.</param>
    /// <exception cref="InvalidDataException">The pending rename budget is exhausted.</exception>
    private void Change(ulong file, ulong parent, long usn, uint reason, FileAttributes attributes, ReadOnlySpan<char> name)
    {
        const uint Deleted = 0x200;
        const uint OldName = 0x1000;
        const uint NewName = 0x2000;
        const uint Link = 0x10000;
        if ((reason & Link) != 0)
        {
            _linksChanged = true;
            return;
        }

        if (file == root || (_entries.TryGetValue(file, out var current) && current.Usn >= usn))
        {
            return;
        }

        if ((reason & Deleted) != 0)
        {
            Remove(file);
            return;
        }

        if ((reason & (OldName | NewName)) == OldName)
        {
            if (_moving.Count >= MaximumEntries)
            {
                throw new InvalidDataException("Too many pending renames.");
            }

            _ = _moving.Add(file);
            return;
        }

        if ((reason & NewName) != 0)
        {
            _ = _moving.Remove(file);
        }

        Store(file, parent, usn, attributes, name);
    }

    /// <summary>Removes a deleted reference and releases any pending rename.</summary>
    /// <param name="file">Full file reference including the slot sequence.</param>
    private void Remove(ulong file)
    {
        _ = _moving.Remove(file);
        if (_entries.Remove(file, out var removed))
        {
            _characters -= removed.Name.Length;
        }
    }

    /// <summary>Copies a borrowed name only on insertion or a spelling change.</summary>
    /// <param name="file">Full file reference.</param>
    /// <param name="parent">Containing directory.</param>
    /// <param name="usn">Last recorded change.</param>
    /// <param name="attributes">File flags.</param>
    /// <param name="name">Borrowed leaf name.</param>
    /// <exception cref="InvalidDataException">Malformed name or table budget exceeded.</exception>
    private void Store(ulong file, ulong parent, long usn, FileAttributes attributes, ReadOnlySpan<char> name)
    {
        if (!NtfsAccess.Valid(name))
        {
            throw new InvalidDataException("Invalid NTFS index component.");
        }

        ref var entry = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_entries, file, out var exists);
        _characters += name.Length - (exists ? entry.Name.Length : 0);
        if (_entries.Count > MaximumEntries || _characters > MaximumCharacters)
        {
            throw new InvalidDataException("NTFS reference table exceeds its budget.");
        }

        var text = name.SequenceEqual(entry.Name) ? entry.Name : name.ToString();
        entry = (parent, usn, attributes, text, false);
    }
}
