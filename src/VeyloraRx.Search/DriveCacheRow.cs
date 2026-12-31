// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Stores a generation header, an individual page or a legacy drive generation.</summary>
[System.Diagnostics.DebuggerDisplay("{Root}: {Pages.Length} pages, format {FormatVersion}")]
internal sealed class DriveCacheRow
{
    /// <summary>Initializes a new instance of the <see cref="DriveCacheRow"/> class.</summary>
    /// <param name="root">Canonical root or page key.</param>
    /// <param name="formatVersion">Packed page format version.</param>
    /// <param name="pages">Header count, packed page or legacy page set.</param>
    public DriveCacheRow(string root, int formatVersion, byte[][] pages)
    {
        Root = root;
        FormatVersion = formatVersion;
        Pages = pages;
    }

    /// <summary>Gets the canonical root or page key.</summary>
    public string Root { get; }

    /// <summary>Gets the packed page format version.</summary>
    public int FormatVersion { get; }

    /// <summary>Gets the payload for this row.</summary>
    public byte[][] Pages { get; }

    /// <summary>Gets the optional journal position committed with these exact pages.</summary>
    public (long JournalId, long Next)? Cursor { get; init; }
}
