// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Ntfs;

/// <summary>Authorizes primary MFT candidates under the worker's current client identity.</summary>
public sealed partial class NtfsIndex
{
    /// <summary>Stages only accessible primary names. Discard the entire staging area on any failure.</summary>
    /// <param name="drive">Trusted volume letter.</param>
    /// <param name="serial">Expected volume serial.</param>
    /// <param name="stage">Synchronous consumer of a borrowed volume-relative directory and a file name.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Checkpoint for the verified table after checking concurrent writes.</returns>
    /// <exception cref="InvalidDataException">The generation could not be confirmed.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public (long JournalId, long Next) VisitVerified(char drive, uint serial, Action<ReadOnlySpan<char>, string> stage, CancellationToken token) =>
        VisitAuthorized(drive, serial, (directory, name, _, _) => stage(directory, name), null, token);

    /// <summary>Advances a staged names-only image across verified data writes without mutating the reusable table.</summary>
    /// <param name="position">Checkpoint before staging.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Fresh watermark on the same journal.</returns>
    /// <exception cref="InvalidDataException">The inventory may have changed.</exception>
    internal (long JournalId, long Next) Confirm((long JournalId, long Next) position, CancellationToken token)
    {
        var end = feed.Checkpoint(token);
        if (!position.Equals(end) && (position.JournalId != end.JournalId || !feed.HasOnlyDataChanges(position, end.Next, this, token)))
        {
            throw new InvalidDataException("NTFS inventory changed during staging.");
        }

        return end;
    }

    /// <summary>Checks identity and visibility against the retained primary record.</summary>
    /// <param name="file">Full file reference.</param>
    /// <param name="parent">Expected containing directory.</param>
    /// <param name="name">Exact indexed name.</param>
    /// <returns>Whether the data write can preserve the staged filename.</returns>
    internal bool MatchesPrimary(ulong file, ulong parent, ReadOnlySpan<char> name) =>
        _entries.TryGetValue(file, out var entry) && entry.Parent == parent && name.SequenceEqual(entry.Name)
        && (entry.Attributes & (Excluded | FileAttributes.Directory)) == 0;

    /// <summary>Stages primary names with verified hard-link metadata.</summary>
    /// <param name="drive">Trusted drive.</param>
    /// <param name="serial">Volume serial.</param>
    /// <param name="stage">Receives the directory, name, full reference and link count.</param>
    /// <param name="rejected">Optional reference consumer for alias discovery.</param>
    /// <param name="token">Worker lifetime.</param>
    /// <returns>Verified checkpoint.</returns>
    /// <exception cref="InvalidDataException">Unverified changes during authorization.</exception>
    private (long JournalId, long Next) VisitAuthorized(char drive, uint serial, Action<ReadOnlySpan<char>, string, ulong, uint> stage, Action<ulong>? rejected, CancellationToken token)
    {
        return Confirm(Visit(Check, stage, rejected, token), token);

        ulong Check(ulong parent, ReadOnlySpan<char> directory, ReadOnlySpan<(string Name, ulong Reference)> files, Span<uint> links) =>
            NtfsAccess.VerifyBatch(drive, directory, (serial, parent), files, links, token);
    }
}
