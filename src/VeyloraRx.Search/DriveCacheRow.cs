// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Stores one complete ordered generation under a drive primary key.</summary>
[System.Diagnostics.DebuggerDisplay("{Root}: {Pages.Length} pages, format {FormatVersion}")]
internal sealed class DriveCacheRow
{
    /// <summary>Initializes a new instance of the <see cref="DriveCacheRow"/> class.</summary>
    /// <param name="root">Canonical drive root.</param>
    /// <param name="formatVersion">Packed page format version.</param>
    /// <param name="pages">Complete ordered packed page set.</param>
    public DriveCacheRow(string root, int formatVersion, byte[][] pages)
    {
        Root = root;
        FormatVersion = formatVersion;
        Pages = pages;
    }

    /// <summary>Gets the canonical drive root.</summary>
    public string Root { get; }

    /// <summary>Gets the packed page format version.</summary>
    public int FormatVersion { get; }

    /// <summary>Gets the complete ordered packed page set.</summary>
    public byte[][] Pages { get; }
}
