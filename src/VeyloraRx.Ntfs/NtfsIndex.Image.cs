// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace VeyloraRx.Ntfs;

/// <summary>Builds an authorized packed generation for a single connected client.</summary>
public sealed partial class NtfsIndex
{
    /// <summary>Gets the current volume and root identity for the requested drive letter.</summary>
    internal Func<char, (uint Serial, ulong Reference)?> ResolveRoot { get; init; } =
        static letter => NtfsAccess.ResolveDirectory(letter, @"\");

    /// <summary>Expands verified aliases and packs them under the current thread identity.</summary>
    /// <param name="drive">Trusted NTFS drive.</param>
    /// <param name="serial">Expected volume serial.</param>
    /// <param name="pack">Synchronous page encoder. The list is borrowed for this call only.</param>
    /// <param name="token">Request lifetime.</param>
    /// <returns>Complete staged pages and their verified checkpoint.</returns>
    /// <exception cref="InvalidDataException">The root or journal changed during generation.</exception>
    public NtfsImage BuildImage(char drive, uint serial, Func<IReadOnlyList<string>, byte[]> pack, CancellationToken token)
    {
        CheckRoot(drive, serial, token);

        var writer = new NtfsPageWriter(pack);
        var prefix = $"{drive}:";
        Action<ulong, ulong, ReadOnlySpan<char>> authorize = Authorize;
        var position = VisitAuthorized(drive, serial, Add, Recover, token);
        var pages = writer.Finish();
        NtfsImage.Validate(serial, position.Next, pages.Length);
        var cursor = Confirm(position, token);
        CheckRoot(drive, serial, token);
        return new(serial, cursor, pages);

        void Recover(ulong reference)
        {
            // Visit borrows existing entries under the publisher lock. Store resets this fact on replay.
            ref var entry = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(_entries, reference);
            if (!entry.SingleName)
            {
                entry.SingleName = NtfsAccess.Alternatives(drive, serial, reference, authorize, token) == 1;
            }
        }

        void Authorize(ulong reference, ulong parent, ReadOnlySpan<char> name)
        {
            const int Capacity = 32_767;
            var buffer = ArrayPool<char>.Shared.Rent(Capacity);
            try
            {
                var storage = buffer.AsSpan(0, Capacity);
                var start = DirectoryStart(parent, storage);
                if (start >= 0)
                {
                    var directory = storage[start..];
                    ReadOnlySpan<(string, ulong)> entry = [(name.ToString(), reference)];
                    if (NtfsAccess.VerifyBatch(drive, directory, (serial, parent), entry, token) != 0)
                    {
                        writer.Add(string.Concat(prefix.AsSpan(), directory, name));
                    }
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer, true);
            }
        }

        void Add(ReadOnlySpan<char> directory, string name, ulong reference, uint links)
        {
            var path = string.Concat(prefix.AsSpan(), directory, name.AsSpan());
            writer.Add(path);
            if (links > 1)
            {
                Expand(path, (serial, reference), links, writer, token);
            }
        }
    }

    /// <summary>Authorizes other hard links without publishing the already staged primary twice.</summary>
    /// <param name="path">Primary file name.</param>
    /// <param name="identity">Verified source identity.</param>
    /// <param name="expected">Number of names observed through the primary file handle.</param>
    /// <param name="writer">Private staging area.</param>
    /// <param name="token">Request lifetime.</param>
    /// <exception cref="InvalidDataException">The set of names changed during enumeration.</exception>
    internal void Expand(string path, (uint Serial, ulong Reference) identity, uint expected, NtfsPageWriter writer, CancellationToken token)
    {
        const int Prefix = 2;
        var seen = 0U;
        var primary = false;
        NtfsLinks.Visit(path, Accept, name => writer.Add(string.Concat(path.AsSpan(0, Prefix), name)), token);
        if (seen != expected || !primary)
        {
            throw new InvalidDataException("NTFS hard links changed while building the generation.");
        }

        bool Accept(ReadOnlySpan<char> name)
        {
            seen++;
            if (name.SequenceEqual(path.AsSpan(Prefix)))
            {
                primary = true;
                return false;
            }

            var directory = name[..(name.LastIndexOf('\\') + 1)];
            return VisibleDirectory(path[0], directory) && Nullable.Equals<(uint, ulong)>(NtfsAccess.Resolve(path[0], name), identity);
        }
    }

    /// <summary>Checks that an alias parent is visible in both the current token and indexed tree.</summary>
    /// <param name="drive">Source volume.</param>
    /// <param name="directory">Volume-relative directory with trailing separator.</param>
    /// <returns>Whether the exact parent chain passes the index filters.</returns>
    internal bool VisibleDirectory(char drive, ReadOnlySpan<char> directory)
    {
        if (NtfsAccess.ResolveDirectory(drive, directory) is not { } parent)
        {
            return false;
        }

        const int Capacity = 32_767;
        var buffer = ArrayPool<char>.Shared.Rent(Capacity);
        try
        {
            var storage = buffer.AsSpan(0, Capacity);
            var start = DirectoryStart(parent.Reference, storage);
            return start >= 0 && directory.SequenceEqual(storage[start..]);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer, true);
        }
    }

    /// <summary>Confirms that the current drive letter still refers to the indexed root.</summary>
    /// <param name="drive">Configured drive letter.</param>
    /// <param name="serial">Expected volume serial.</param>
    /// <param name="token">Request lifetime.</param>
    /// <exception cref="InvalidDataException">The drive changed or became inaccessible.</exception>
    private void CheckRoot(char drive, uint serial, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Nullable.Equals<(uint, ulong)>(ResolveRoot(drive), (serial, root)))
        {
            throw new InvalidDataException("The indexed NTFS root is no longer available.");
        }

        token.ThrowIfCancellationRequested();
    }
}
