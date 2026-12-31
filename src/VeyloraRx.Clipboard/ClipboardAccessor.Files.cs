// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace VeyloraRx.Clipboard;

/// <summary>Decodes shell file lists without taking ownership of the native allocation.</summary>
internal sealed partial class ClipboardAccessor
{
    /// <summary>Windows CF_HDROP.</summary>
    private const uint FileDrop = 15;

    /// <summary>Maximum batch shared with the copy worker.</summary>
    private const int MaximumItems = 1_024;

    /// <summary>Reads a complete DROPFILES block, including older ANSI sources.</summary>
    /// <param name="block">Locked global memory, including the native header.</param>
    /// <returns>All paths in shell order, or an empty batch on malformed input.</returns>
    internal static unsafe string[] ParseDrop(ReadOnlySpan<byte> block)
    {
        const int Wide = 16;
        if (block.Length is <= DropHeader or > (int)MaximumBytes)
        {
            return [];
        }

        var offset = BinaryPrimitives.ReadInt32LittleEndian(block);
        if (offset < DropHeader || offset >= block.Length)
        {
            return [];
        }

        var names = block[offset..];
        if (BinaryPrimitives.ReadInt32LittleEndian(block[Wide..]) != 0)
        {
            return DecodePaths(MemoryMarshal.Cast<byte, char>(names));
        }

        fixed (byte* address = names)
        {
            return DecodePaths(Marshal.PtrToStringAnsi((nint)address, names.Length));
        }
    }

    /// <summary>Captures paths only on explicit paste.</summary>
    /// <param name="owner">Reader window.</param>
    /// <returns>Complete selection or an empty array on failure.</returns>
    internal string[] ReadFiles(nint owner)
    {
        if (!_native.OpenClipboard(owner))
        {
            return [];
        }

        try
        {
            return ReadDrop(_native.GetClipboardData(FileDrop));
        }
        finally
        {
            _ = _native.CloseClipboard();
        }
    }

    /// <summary>Releases the native lock before surrendering the drop handle.</summary>
    /// <param name="drop">Borrowed shell payload.</param>
    /// <returns>Managed paths independent of the native allocation.</returns>
    internal unsafe string[] ReadDrop(nint drop)
    {
        var address = _native.GlobalLock(drop);
        if (address == 0)
        {
            return [];
        }

        try
        {
            var size = _native.GlobalSize(drop);
            return size > MaximumBytes ? [] : ParseDrop(new((void*)address, (int)size));
        }
        finally
        {
            _ = _native.GlobalUnlock(drop);
        }
    }

    /// <summary>Validates the whole list before creating any path strings.</summary>
    /// <param name="names">Double-null terminated names followed by possible allocation padding.</param>
    /// <returns>Ordered copy sources or an empty batch.</returns>
    private static string[] DecodePaths(ReadOnlySpan<char> names)
    {
        var end = names.IndexOf("\0\0", StringComparison.Ordinal);
        if (end <= 0)
        {
            return [];
        }

        names = names[..end];
        Span<Range> ranges = stackalloc Range[MaximumItems + 1];
        var count = names.Split(ranges, '\0');
        if (count > MaximumItems)
        {
            return [];
        }

        foreach (var range in ranges[..count])
        {
            var path = names[range];
            if (!Path.IsPathFullyQualified(path) || Path.GetFileName(Path.TrimEndingDirectorySeparator(path)).IsEmpty)
            {
                return [];
            }
        }

        var paths = new string[count];
        for (var index = 0; index < count; index++)
        {
            paths[index] = names[ranges[index]].ToString();
        }

        return paths;
    }
}
