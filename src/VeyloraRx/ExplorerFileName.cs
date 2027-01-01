// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace VeyloraRx;

/// <summary>Supplies a prefix length for DrawText without changing the file name or allocating a substring.</summary>
internal static class ExplorerFileName
{
    /// <summary>Common data formats. Keep unfamiliar suffixes and launchable file types visible.</summary>
    private static readonly FrozenSet<string> Optional = FrozenSet.ToFrozenSet(
        [
            ".txt", ".md", ".csv", ".pdf", ".rtf", ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp",
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic", ".avif",
            ".mp3", ".m4a", ".flac", ".wav", ".ogg", ".mp4", ".mkv", ".mov", ".avi", ".webm",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Retains dotfiles, folders and titles without a recognised extension.</summary>
    /// <param name="row">Original item.</param>
    /// <param name="showExtensions">Display the complete file name.</param>
    /// <returns>Number of UTF-16 characters to paint.</returns>
    internal static int Length(in Tile row, bool showExtensions)
    {
        var title = row.Title;
        if (showExtensions || row.Verb != "file")
        {
            return title.Length;
        }

        var dot = title.LastIndexOf('.');
        return dot > 0 && title[0] != '.' && !title.AsSpan(0, dot).IsWhiteSpace()
            && Optional.GetAlternateLookup<ReadOnlySpan<char>>().Contains(title.AsSpan(dot))
            ? dot
            : title.Length;
    }
}
