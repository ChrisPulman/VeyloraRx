// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace VeyloraRx.Windows;

/// <summary>Calls documented COM and keyboard APIs without runtime COM marshalling.</summary>
[System.Diagnostics.DebuggerDisplay("Documented Windows desktop calls")]
internal sealed unsafe class DesktopNativeApi : IDesktopNativeApi
{
    /// <summary>Defines STA initialization.</summary>
    private const uint ApartmentThreaded = 2;

    /// <summary>Defines in-process COM activation.</summary>
    private const uint InProcess = 1;

    /// <summary>Defines IUnknown Release.</summary>
    private const int ReleaseSlot = 2;

    /// <summary>Defines documented membership query.</summary>
    private const int CurrentSlot = 3;

    /// <summary>Defines documented desktop identity query.</summary>
    private const int DesktopSlot = 4;

    /// <summary>Defines documented owned-window movement.</summary>
    private const int MoveSlot = 5;

    /// <summary>Defines a 64-bit pointer width.</summary>
    private const int WidePointer = 8;

    /// <summary>Defines a 64-bit INPUT size.</summary>
    private const int WideInputSize = 40;

    /// <summary>Defines a 32-bit INPUT size.</summary>
    private const int NarrowInputSize = 28;

    /// <summary>Defines maximum shortcut event storage.</summary>
    private const int InputCapacity = 240;

    /// <summary>Defines the keyboard union offset on 32-bit Windows.</summary>
    private const int NarrowUnionOffset = 4;

    /// <summary>Defines the keyboard flags offset inside KEYBDINPUT.</summary>
    private const int FlagsOffset = 4;

    /// <summary>Defines keyboard INPUT type.</summary>
    private const uint KeyboardInput = 1;

    /// <summary>Defines key-release flags.</summary>
    private const uint KeyUp = 2;

    /// <summary>Defines extended-key flags.</summary>
    private const uint Extended = 1;

    /// <summary>Defines the COM class identity.</summary>
    private static readonly Guid _classId = new("AA509086-5CA9-4C25-8F95-589D3C07B48A");

    /// <summary>Defines the documented COM interface identity.</summary>
    private static readonly Guid _interfaceId = new("A5CD92FF-29BE-454C-8D04-D82879FB3F1B");

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int InitializeApartment() => NativeMethods.CoInitializeEx(0, ApartmentThreaded);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int CreateManager(out nint manager) => NativeMethods.CoCreateInstance(in _classId, 0, InProcess, in _interfaceId, out manager);

    /// <inheritdoc />
    public int IsCurrent(nint manager, nint window, out int current)
    {
        var table = *(nint**)manager;
        var value = 0;
        var result = ((delegate* unmanaged[Stdcall]<nint, nint, int*, int>)table[CurrentSlot])(manager, window, &value);
        current = value;
        return result;
    }

    /// <inheritdoc />
    public int GetDesktop(nint manager, nint window, out Guid desktop)
    {
        var table = *(nint**)manager;
        var value = Guid.Empty;
        var result = ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int>)table[DesktopSlot])(manager, window, &value);
        desktop = value;
        return result;
    }

    /// <inheritdoc />
    public int Move(nint manager, nint window, in Guid desktop)
    {
        var table = *(nint**)manager;
        fixed (Guid* destination = &desktop)
        {
            return ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int>)table[MoveSlot])(manager, window, destination);
        }
    }

    /// <inheritdoc />
    public void Release(nint manager)
    {
        var table = *(nint**)manager;
        _ = ((delegate* unmanaged[Stdcall]<nint, uint>)table[ReleaseSlot])(manager);
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void UninitializeApartment() => NativeMethods.CoUninitialize();

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public short KeyState(int key) => NativeMethods.GetAsyncKeyState(key);

    /// <inheritdoc />
    public uint GetProcessId(nint window)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window, out var process);
        return process;
    }

    /// <inheritdoc />
    public uint SendInputs(ReadOnlySpan<DesktopKey> keys)
    {
        Span<byte> buffer = stackalloc byte[InputCapacity];
        var size = EncodeInputs(keys, buffer, IntPtr.Size);
        fixed (byte* input = buffer)
        {
            return NativeMethods.SendInput((uint)keys.Length, input, size);
        }
    }

    /// <summary>Encodes native INPUT records with pointer-width-correct union alignment.</summary>
    /// <param name="keys">The keyboard events.</param>
    /// <param name="buffer">The bounded native storage.</param>
    /// <param name="pointerSize">The process pointer width.</param>
    /// <returns>The native INPUT size.</returns>
    internal static int EncodeInputs(ReadOnlySpan<DesktopKey> keys, Span<byte> buffer, int pointerSize)
    {
        var wide = pointerSize == WidePointer;
        var size = wide ? WideInputSize : NarrowInputSize;
        var unionOffset = wide ? WidePointer : NarrowUnionOffset;
        buffer.Clear();
        for (var index = 0; index < keys.Length; index++)
        {
            var record = buffer.Slice(index * size, size);
            var key = keys[index];
            BinaryPrimitives.WriteUInt32LittleEndian(record, KeyboardInput);
            BinaryPrimitives.WriteUInt16LittleEndian(record[unionOffset..], key.VirtualKey);
            var flags = (key.KeyUp ? KeyUp : 0) | (key.Extended ? Extended : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(record[(unionOffset + FlagsOffset)..], flags);
        }

        return size;
    }
}
