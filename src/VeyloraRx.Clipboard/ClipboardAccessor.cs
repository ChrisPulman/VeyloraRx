// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Clipboard;

/// <summary>Provides synchronous Unicode clipboard access. Call from a Windows message thread.</summary>
[DebuggerDisplay("Clipboard access")]
internal sealed class ClipboardAccessor
{
    /// <summary>The Unicode text format.</summary>
    private const uint UnicodeFormat = 13;

    /// <summary>The UTF-16 character width.</summary>
    private const int CharacterBytes = 2;

    /// <summary>The maximum accepted allocation.</summary>
    private const uint MaximumBytes = 1_048_576;

    /// <summary>The native operations.</summary>
    private readonly IClipboardNative _native;

    /// <summary>Initializes a new instance of the <see cref="ClipboardAccessor"/> class.</summary>
    /// <param name="native">Native operations.</param>
    internal ClipboardAccessor(IClipboardNative native) => _native = native;

    /// <summary>Writes Unicode text, transferring the allocated memory to Windows only on success.</summary>
    /// <param name="owner">A valid owner window handle.</param>
    /// <param name="text">The text, without embedded null characters.</param>
    /// <returns>Whether the clipboard accepted the text.</returns>
    internal bool WriteText(nint owner, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (owner == 0 || text.Length > (MaximumBytes / CharacterBytes) - 1 || text.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        var memory = _native.GlobalAlloc(0x42, checked((nuint)(text.Length + 1) * CharacterBytes));
        if (memory == 0)
        {
            return false;
        }

        try
        {
            var pointer = _native.GlobalLock(memory);
            if (pointer == 0)
            {
                return false;
            }

            try
            {
                unsafe
                {
                    text.AsSpan().CopyTo(new((void*)pointer, text.Length));
                    ((char*)pointer)[text.Length] = '\0';
                }
            }
            finally
            {
                _ = _native.GlobalUnlock(memory);
            }

            if (!_native.OpenClipboard(owner))
            {
                return false;
            }

            try
            {
                if (!_native.EmptyClipboard() || _native.SetClipboardData(UnicodeFormat, memory) == 0)
                {
                    return false;
                }

                memory = 0;
                return true;
            }
            finally
            {
                _ = _native.CloseClipboard();
            }
        }
        finally
        {
            if (memory != 0)
            {
                _ = _native.GlobalFree(memory);
            }
        }
    }

    /// <summary>Reads text, or returns null when unavailable, busy, malformed, or larger than 1 MiB.</summary>
    /// <param name="owner">An optional reader window handle.</param>
    /// <returns>The current Unicode text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string? ReadText(nint owner) => Read(owner, false);

    /// <summary>Reads bounded text while optionally enforcing producer privacy.</summary>
    /// <param name="owner">The reader owner.</param>
    /// <param name="monitor">Whether history privacy applies.</param>
    /// <returns>Readable text, or null.</returns>
    internal string? Read(nint owner, bool monitor)
    {
        if (!_native.OpenClipboard(owner))
        {
            return null;
        }

        try
        {
            if (monitor && (IsExcluded("ExcludeClipboardContentFromMonitorProcessing", false) || IsExcluded("CanIncludeInClipboardHistory", true)))
            {
                return null;
            }

            var handle = _native.GetClipboardData(UnicodeFormat);
            var size = _native.GlobalSize(handle);
            if (size < CharacterBytes || size > MaximumBytes || size % CharacterBytes != 0)
            {
                return null;
            }

            var pointer = _native.GlobalLock(handle);
            if (pointer == 0)
            {
                return null;
            }

            try
            {
                unsafe
                {
                    var chars = new ReadOnlySpan<char>((void*)pointer, (int)(size / CharacterBytes));
                    var terminator = chars.IndexOf('\0');
                    return terminator < 0 ? null : new string(chars[..terminator]);
                }
            }
            finally
            {
                _ = _native.GlobalUnlock(handle);
            }
        }
        finally
        {
            _ = _native.CloseClipboard();
        }
    }

    /// <summary>Checks a producer privacy format, failing closed on invalid data.</summary>
    /// <param name="name">The registered format name.</param>
    /// <param name="zeroExcludes">Whether a zero DWORD excludes retention.</param>
    /// <returns>Whether retention is excluded.</returns>
    private bool IsExcluded(string name, bool zeroExcludes)
    {
        var format = _native.RegisterClipboardFormat(name);
        if (format == 0)
        {
            return true;
        }

        if (!_native.IsClipboardFormatAvailable(format))
        {
            return false;
        }

        if (!zeroExcludes)
        {
            return true;
        }

        var handle = _native.GetClipboardData(format);
        if (handle == 0 || _native.GlobalSize(handle) != sizeof(int))
        {
            return true;
        }

        var pointer = _native.GlobalLock(handle);
        if (pointer == 0)
        {
            return true;
        }

        try
        {
            return Marshal.ReadInt32(pointer) != 1;
        }
        finally
        {
            _ = _native.GlobalUnlock(handle);
        }
    }
}
