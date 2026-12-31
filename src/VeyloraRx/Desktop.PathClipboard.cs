// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Copies bounded filesystem selections as plain text without replacing a pending transfer.</summary>
internal sealed partial class Desktop
{
    /// <summary>Formats one quoted absolute path per line within the Unicode clipboard budget.</summary>
    /// <param name="paths">Complete selection in display order.</param>
    /// <returns>The clipboard text, or an empty string for an invalid or oversized selection.</returns>
    internal static string FormatPaths(string[] paths)
    {
        const int MaximumCharacters = 524_287;
        const int Overhead = 4;
        const int Separator = 2;
        if (paths.Length is 0 or > MaximumItems)
        {
            return string.Empty;
        }

        var length = (paths.Length * Overhead) - Separator;
        foreach (var path in paths)
        {
            if (path.Length > MaximumCharacters - length || !Path.IsPathFullyQualified(path) || path.AsSpan().ContainsAny("\"\r\n\0"))
            {
                return string.Empty;
            }

            length += path.Length;
        }

        return string.Create(length, paths, static (buffer, selection) =>
        {
            var offset = 0;
            foreach (var path in selection)
            {
                if (offset != 0)
                {
                    buffer[offset] = '\r';
                    offset++;
                    buffer[offset] = '\n';
                    offset++;
                }

                buffer[offset] = '"';
                offset++;
                path.CopyTo(buffer[offset..]);
                offset += path.Length;
                buffer[offset] = '"';
                offset++;
            }
        });
    }

    /// <summary>Resolves the frozen compact selection.</summary>
    /// <returns>Empty on success or a message for the panel.</returns>
    private string CopyCompactPaths()
    {
        var paths = CanShowProperties(_fileSelection) ? [_fileSelection.Target] : _menuPaths;
        _menuPaths = [];
        return CopyPaths(Panel, paths);
    }

    /// <summary>Writes the entire selection on the owning window thread.</summary>
    /// <param name="owner">Window owning the operation.</param>
    /// <param name="paths">Selected paths in list order.</param>
    /// <returns>Empty on success or a message for the invoking surface.</returns>
    private string CopyPaths(nint owner, string[] paths)
    {
        var text = FormatPaths(paths);
        if (text.Length == 0)
        {
            return "Select up to 1,024 files or folders with paths that fit the clipboard.";
        }

        return WriteClipboard(owner, text) ? string.Empty : "Could not copy paths to the Windows clipboard.";
    }
}
