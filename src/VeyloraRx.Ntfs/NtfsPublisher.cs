// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Principal;

namespace VeyloraRx.Ntfs;

/// <summary>Serializes updates to one trusted volume table and stages a fresh image for each authenticated request.</summary>
/// <param name="drive">Configured uppercase drive letter.</param>
/// <param name="serial">Volume serial paired with the feed.</param>
/// <param name="root">Root file reference of the same volume.</param>
/// <param name="feed">Service-owned read-only feed kept open across requests.</param>
/// <param name="pack">Synchronous filename page encoder.</param>
[System.Diagnostics.DebuggerDisplay("Busy = {_busy}")]
public sealed class NtfsPublisher(char drive, uint serial, ulong root, NtfsFeed feed, Func<IReadOnlyList<string>, byte[]> pack)
{
    /// <summary>Raw references only. Access checks and packed pages are local to each request.</summary>
    private readonly NtfsIndex _index = new(feed, root);

    /// <summary>Prevents concurrent refreshes without queuing clients behind a slow volume.</summary>
    private int _busy;

    /// <summary>Serves one request. The host selects an allowed volume from its own registered feeds under impersonation.</summary>
    /// <param name="endpoint">Discovery identifier for the page protocol.</param>
    /// <param name="resolve">Authenticated account and requested drive to configured publisher, or null to decline.</param>
    /// <param name="token">Service lifetime.</param>
    /// <returns>Whether a complete image was delivered.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<bool> OfferAsync(Guid endpoint, Func<SecurityIdentifier, char, NtfsPublisher?> resolve, CancellationToken token) =>
        NtfsSession.OfferPagesAsync(endpoint, (user, letter, lifetime) => resolve(user, letter)?.Build(letter, lifetime), token);

    /// <summary>Refreshes before authorization and restages once if the journal advances during encoding.</summary>
    /// <param name="letter">Requested drive.</param>
    /// <param name="token">Request deadline.</param>
    /// <returns>A fully checked image or null when the drive cannot be served.</returns>
    internal NtfsImage? Build(char letter, CancellationToken token)
    {
        if (letter != drive || Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            return null;
        }

        try
        {
            var start = _index.RefreshForPublication(token);
            try
            {
                return _index.BuildImage(drive, serial, pack, token);
            }
            catch (InvalidDataException)
            {
                var end = feed.Checkpoint(token);
                if (end.JournalId != start.JournalId || end.Next <= start.Next)
                {
                    throw;
                }
            }

            _ = _index.RefreshForPublication(token);
            return _index.BuildImage(drive, serial, pack, token);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }
}
