// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VeyloraRx.Clipboard;

namespace VeyloraRx.Clipboard.Tests;

/// <summary>Owns simulated native clipboard buffers without accessing the desktop clipboard.</summary>
[DebuggerDisplay("Simulated clipboard")]
internal sealed class FakeClipboardNative : IClipboardNative, IDisposable
{
    /// <summary>The history format identifier.</summary>
    private const uint HistoryFormat = 2;

    /// <summary>All memory allocations owned by this simulation.</summary>
    private readonly List<nint> _allocations = [];

    /// <summary>Gets the optional movable memory allocator used for shell interoperability.</summary>
    internal WindowsClipboardNative? Heap { get; init; }

    /// <summary>Gets or sets the selected failure mode.</summary>
    internal string Failure { get; set; } = string.Empty;

    /// <summary>Gets or sets the simulated text buffer.</summary>
    internal nint Data { get; set; }

    /// <summary>Gets or sets the simulated allocation size.</summary>
    internal nuint Size { get; set; }

    /// <summary>Gets or sets whether the producer prohibits monitoring.</summary>
    internal bool Excluded { get; set; }

    /// <summary>Gets or sets whether a history format is present.</summary>
    internal bool HistoryFlag { get; set; }

    /// <summary>Gets the number of closes.</summary>
    internal int Closes { get; private set; }

    /// <summary>Gets the number of unlocks.</summary>
    internal int Unlocks { get; private set; }

    /// <summary>Gets the number of free attempts.</summary>
    internal int Frees { get; private set; }

    /// <summary>Gets the last attempted write format.</summary>
    internal uint LastFormat { get; private set; }

    /// <inheritdoc/>
    public bool OpenClipboard(nint owner) => Failure != "open";

    /// <inheritdoc/>
    public bool CloseClipboard()
    {
        Closes++;
        return true;
    }

    /// <inheritdoc/>
    public bool EmptyClipboard() => Failure != "empty";

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint GetClipboardData(uint format) => Data;

    /// <inheritdoc/>
    public nint SetClipboardData(uint format, nint memory)
    {
        LastFormat = format;
        Data = memory;
        return Failure == "set" ? 0 : memory;
    }

    /// <inheritdoc/>
    public uint RegisterClipboardFormat(string name)
    {
        if (Failure == "register")
        {
            return 0;
        }

        return name == "CanIncludeInClipboardHistory" ? HistoryFormat : 1U;
    }

    /// <inheritdoc/>
    public bool IsClipboardFormatAvailable(uint format) => format == 1 ? Excluded : HistoryFlag;

    /// <inheritdoc/>
    public nint GlobalAlloc(uint flags, nuint size)
    {
        if (Failure == "allocate")
        {
            return 0;
        }

        var memory = Heap?.GlobalAlloc(flags, size) ?? Marshal.AllocHGlobal((nint)size);
        Size = size;
        _allocations.Add(memory);
        return memory;
    }

    /// <inheritdoc/>
    public nint GlobalFree(nint memory)
    {
        Frees++;
        return 0;
    }

    /// <inheritdoc/>
    public nint GlobalLock(nint memory) => Failure == "lock" ? 0 : Heap?.GlobalLock(memory) ?? memory;

    /// <inheritdoc/>
    public bool GlobalUnlock(nint memory)
    {
        Unlocks++;
        return Heap?.GlobalUnlock(memory) ?? true;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nuint GlobalSize(nint memory) => Size;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var memory in _allocations)
        {
            if (Heap is null)
            {
                Marshal.FreeHGlobal(memory);
            }
            else
            {
                _ = Heap.GlobalFree(memory);
            }
        }

        _allocations.Clear();
    }

    /// <summary>Allocates a simulated text format.</summary>
    /// <param name="text">The Unicode content.</param>
    internal void SetText(string text)
    {
        Data = Marshal.StringToHGlobalUni(text);
        _allocations.Add(Data);
        Size = (nuint)((text.Length + 1) * sizeof(char));
    }
}
