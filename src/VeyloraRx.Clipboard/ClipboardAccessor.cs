// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Clipboard;

/// <summary>Provides synchronous Unicode clipboard access. Call from a Windows message thread.</summary>
[DebuggerDisplay("Clipboard access")]
internal sealed partial class ClipboardAccessor
{
    /// <summary>The Unicode text format.</summary>
    private const uint UnicodeFormat = 13;

    /// <summary>The UTF-16 character width.</summary>
    private const int CharacterBytes = 2;

    /// <summary>The maximum accepted allocation.</summary>
    private const uint MaximumBytes = 1_048_576;

    /// <summary>DWORD offset, POINT, nonclient flag and Unicode flag in DROPFILES.</summary>
    private const int DropHeader = 20;

    /// <summary>The native operations.</summary>
    private readonly IClipboardNative _native;

    /// <summary>Sequence of the most recent successful write by this accessor.</summary>
    private uint _written;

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

        return Write(owner, UnicodeFormat, (text.Length + 1) * CharacterBytes, text, []);
    }

    /// <summary>Publishes existing path references without opening the files.</summary>
    /// <param name="owner">Clipboard owner.</param>
    /// <param name="files">Fully qualified file or folder names in display order.</param>
    /// <param name="offer">Optional OLE receiver taking ownership of a complete block on success.</param>
    /// <returns>Whether the complete selection was published.</returns>
    internal bool WriteFiles(nint owner, ReadOnlySpan<string> files, Func<nint, nint, bool>? offer = null)
    {
        if (owner == 0 || files.Length is 0 or > MaximumItems)
        {
            return false;
        }

        var bytes = DropHeader + CharacterBytes;
        foreach (var path in files)
        {
            if (string.IsNullOrEmpty(path) || path.Length >= (MaximumBytes - bytes) / CharacterBytes
                || !Path.IsPathFullyQualified(path) || path.AsSpan().ContainsAny("\"\r\n\0"))
            {
                return false;
            }

            bytes += (path.Length + 1) * CharacterBytes;
        }

        return Write(owner, FileDrop, bytes, default, files, offer);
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
            var handle = monitor ? ReadApprovedHandle() : _native.GetClipboardData(UnicodeFormat);
            if (handle == 0)
            {
                return null;
            }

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

    /// <summary>Fills the locked block in place without allocating a joined string.</summary>
    /// <param name="buffer">Owned clipboard storage.</param>
    /// <param name="text">Unicode text for a text write.</param>
    /// <param name="files">Paths for a file write.</param>
    private static void Fill(Span<byte> buffer, ReadOnlySpan<char> text, ReadOnlySpan<string> files)
    {
        if (files.IsEmpty)
        {
            var chars = MemoryMarshal.Cast<byte, char>(buffer);
            text.CopyTo(chars);
            chars[^1] = '\0';
            return;
        }

        var header = MemoryMarshal.Cast<byte, int>(buffer[..DropHeader]);
        header.Clear();
        header[0] = DropHeader;
        header[^1] = 1;
        var names = MemoryMarshal.Cast<byte, char>(buffer[DropHeader..]);
        foreach (var path in files)
        {
            path.AsSpan().CopyTo(names);
            names[path.Length] = '\0';
            names = names[(path.Length + 1)..];
        }

        names[0] = '\0';
    }

    /// <summary>Transfers ownership only when the complete native write succeeds.</summary>
    /// <param name="owner">Clipboard owner.</param>
    /// <param name="format">Windows clipboard format.</param>
    /// <param name="bytes">Exact allocation size.</param>
    /// <param name="text">Optional text payload.</param>
    /// <param name="files">Optional path payload.</param>
    /// <param name="offer">Optional alternative to publishing on the clipboard.</param>
    /// <returns>Whether ownership transferred.</returns>
    private bool Write(nint owner, uint format, int bytes, ReadOnlySpan<char> text, ReadOnlySpan<string> files, Func<nint, nint, bool>? offer = null)
    {
        var memory = _native.GlobalAlloc(0x42, (nuint)bytes);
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
                    Fill(new((void*)pointer, bytes), text, files);
                }
            }
            finally
            {
                _ = _native.GlobalUnlock(memory);
            }

            if (offer is not null)
            {
                if (!offer(owner, memory))
                {
                    return false;
                }

                memory = 0;
                return true;
            }

            return Publish(owner, format, ref memory);
        }
        finally
        {
            if (memory != 0)
            {
                _ = _native.GlobalFree(memory);
            }
        }
    }

    /// <summary>Publishes an allocated block and records clipboard ownership.</summary>
    /// <param name="owner">Clipboard owner.</param>
    /// <param name="format">Clipboard format.</param>
    /// <param name="memory">Cleared on ownership transfer.</param>
    /// <returns>Whether the clipboard accepted the block.</returns>
    private bool Publish(nint owner, uint format, ref nint memory)
    {
        if (!_native.OpenClipboard(owner))
        {
            return false;
        }

        try
        {
            if (!_native.EmptyClipboard() || _native.SetClipboardData(format, memory) == 0)
            {
                return false;
            }

            memory = 0;
            _written = _native.Sequence;
            return true;
        }
        finally
        {
            _ = _native.CloseClipboard();
        }
    }

    /// <summary>Checks consent before requesting text and again after delayed rendering.</summary>
    /// <returns>Approved Unicode data, or zero without copying rejected text.</returns>
    private nint ReadApprovedHandle()
    {
        var sequence = _native.Sequence;
        if (sequence == 0 || sequence == _written)
        {
            return 0;
        }

        var exclude = _native.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        var ignore = _native.RegisterClipboardFormat("Clipboard Viewer Ignore");
        var history = _native.RegisterClipboardFormat("CanIncludeInClipboardHistory");
        if (exclude == 0 || ignore == 0 || history == 0 || PrivateFormats(exclude, ignore) || DeniesHistory(history))
        {
            return 0;
        }

        var data = _native.GetClipboardData(UnicodeFormat);
        return DeniesHistory(history) || PrivateFormats(exclude, ignore) ? 0 : data;
    }

    /// <summary>Rejects monitoring opt-outs and accompanying text on file selections.</summary>
    /// <param name="exclude">Monitor exclusion identifier.</param>
    /// <param name="ignore">Viewer exclusion identifier.</param>
    /// <returns>Whether the advertised formats forbid text retention.</returns>
    private bool PrivateFormats(uint exclude, uint ignore) =>
        _native.IsClipboardFormatAvailable(exclude) || _native.IsClipboardFormatAvailable(ignore) || _native.IsClipboardFormatAvailable(FileDrop);

    /// <summary>Rejects any present history permission other than an explicit DWORD one.</summary>
    /// <param name="format">Registered history permission.</param>
    /// <returns>Whether retention is excluded.</returns>
    private bool DeniesHistory(uint format)
    {
        if (!_native.IsClipboardFormatAvailable(format))
        {
            return false;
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
