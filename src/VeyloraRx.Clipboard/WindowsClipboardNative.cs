// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Clipboard;

/// <summary>Windows operations bound once to System32 exports, without runtime marshaling.</summary>
[DebuggerDisplay("Windows clipboard function bindings")]
internal sealed unsafe class WindowsClipboardNative : IClipboardNative
{
    /// <summary>The process-lifetime User32 module.</summary>
    private static readonly nint User32 = NativeLibrary.Load("user32.dll", typeof(WindowsClipboardNative).Assembly, DllImportSearchPath.System32);

    /// <summary>The process-lifetime Kernel32 module.</summary>
    private static readonly nint Kernel32 = NativeLibrary.Load("kernel32.dll", typeof(WindowsClipboardNative).Assembly, DllImportSearchPath.System32);

    /// <summary>The bound clipboard sequence query.</summary>
    private readonly delegate* unmanaged[Stdcall]<uint> _sequence;

    /// <summary>The bound OpenClipboard export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, int> _openClipboard;

    /// <summary>The bound CloseClipboard export.</summary>
    private readonly delegate* unmanaged[Stdcall]<int> _closeClipboard;

    /// <summary>The bound EmptyClipboard export.</summary>
    private readonly delegate* unmanaged[Stdcall]<int> _emptyClipboard;

    /// <summary>The bound GetClipboardData export.</summary>
    private readonly delegate* unmanaged[Stdcall]<uint, nint> _getClipboardData;

    /// <summary>The bound SetClipboardData export.</summary>
    private readonly delegate* unmanaged[Stdcall]<uint, nint, nint> _setClipboardData;

    /// <summary>The bound RegisterClipboardFormat export.</summary>
    private readonly delegate* unmanaged[Stdcall]<char*, uint> _registerClipboardFormat;

    /// <summary>The bound IsClipboardFormatAvailable export.</summary>
    private readonly delegate* unmanaged[Stdcall]<uint, int> _isClipboardFormatAvailable;

    /// <summary>The bound GlobalAlloc export.</summary>
    private readonly delegate* unmanaged[Stdcall]<uint, nuint, nint> _globalAlloc;

    /// <summary>The bound GlobalFree export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, nint> _globalFree;

    /// <summary>The bound GlobalLock export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, nint> _globalLock;

    /// <summary>The bound GlobalUnlock export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, int> _globalUnlock;

    /// <summary>The bound GlobalSize export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, nuint> _globalSize;

    /// <summary>Initializes a new instance of the <see cref="WindowsClipboardNative"/> class.</summary>
    internal WindowsClipboardNative()
        : this(Resolve)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsClipboardNative"/> class.</summary>
    /// <param name="resolve">The native export resolver.</param>
    internal WindowsClipboardNative(Func<string, nint> resolve)
    {
        _sequence = (delegate* unmanaged[Stdcall]<uint>)resolve("GetClipboardSequenceNumber");
        _openClipboard = (delegate* unmanaged[Stdcall]<nint, int>)resolve("OpenClipboard");
        _closeClipboard = (delegate* unmanaged[Stdcall]<int>)resolve("CloseClipboard");
        _emptyClipboard = (delegate* unmanaged[Stdcall]<int>)resolve("EmptyClipboard");
        _getClipboardData = (delegate* unmanaged[Stdcall]<uint, nint>)resolve("GetClipboardData");
        _setClipboardData = (delegate* unmanaged[Stdcall]<uint, nint, nint>)resolve("SetClipboardData");
        _registerClipboardFormat = (delegate* unmanaged[Stdcall]<char*, uint>)resolve("RegisterClipboardFormat");
        _isClipboardFormatAvailable = (delegate* unmanaged[Stdcall]<uint, int>)resolve("IsClipboardFormatAvailable");
        _globalAlloc = (delegate* unmanaged[Stdcall]<uint, nuint, nint>)resolve("GlobalAlloc");
        _globalFree = (delegate* unmanaged[Stdcall]<nint, nint>)resolve("GlobalFree");
        _globalLock = (delegate* unmanaged[Stdcall]<nint, nint>)resolve("GlobalLock");
        _globalUnlock = (delegate* unmanaged[Stdcall]<nint, int>)resolve("GlobalUnlock");
        _globalSize = (delegate* unmanaged[Stdcall]<nint, nuint>)resolve("GlobalSize");
    }

    /// <inheritdoc/>
    public uint Sequence => _sequence();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool OpenClipboard(nint owner) => _openClipboard(owner) != 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CloseClipboard() => _closeClipboard() != 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool EmptyClipboard() => _emptyClipboard() != 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint GetClipboardData(uint format) => _getClipboardData(format);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint SetClipboardData(uint format, nint memory) => _setClipboardData(format, memory);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint RegisterClipboardFormat(string name)
    {
        fixed (char* pointer = name)
        {
            return _registerClipboardFormat(pointer);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsClipboardFormatAvailable(uint format) => _isClipboardFormatAvailable(format) != 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint GlobalAlloc(uint flags, nuint size) => _globalAlloc(flags, size);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint GlobalFree(nint memory) => _globalFree(memory);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint GlobalLock(nint memory) => _globalLock(memory);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool GlobalUnlock(nint memory) => _globalUnlock(memory) != 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nuint GlobalSize(nint memory) => _globalSize(memory);

    /// <summary>Resolves only fixed Windows function names from System32 modules.</summary>
    /// <param name="name">The function name.</param>
    /// <returns>The unmanaged function address.</returns>
    private static nint Resolve(string name)
    {
        var module = name.StartsWith("Global", StringComparison.Ordinal) ? Kernel32 : User32;
        var export = name == "RegisterClipboardFormat" ? "RegisterClipboardFormatW" : name;
        return NativeLibrary.GetExport(module, export);
    }
}
