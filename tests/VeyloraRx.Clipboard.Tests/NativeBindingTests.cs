// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TUnit.Assertions;
using TUnit.Core;

namespace VeyloraRx.Clipboard.Tests;

/// <summary>Verifies the ABI using injected unmanaged callbacks and owned global memory only.</summary>
[DebuggerDisplay("Isolated native clipboard bindings")]
public sealed class NativeBindingTests
{
    /// <summary>The simulated owner.</summary>
    private const int Owner = 42;

    /// <summary>The simulated registered format.</summary>
    private const uint Format = 72;

    /// <summary>The owned buffer size.</summary>
    private const nuint BufferSize = 16;

    /// <summary>The zero-initialized movable allocation flags.</summary>
    private const uint AllocationFlags = 0x42;

    /// <summary>The test value written only to owned memory.</summary>
    private const int MemoryValue = 314;

    /// <summary>The facade round-trip text.</summary>
    private const string FacadeText = "facade Unicode λ🙂";

    /// <summary>Checks every clipboard binding against an unmanaged stub, without calling User32 clipboard exports.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task NativeClipboardCallsUseInjectedAddresses()
    {
        var native = new WindowsClipboardNative(ResolveStub);
        await Assert.That(native.Sequence).IsEqualTo(uint.MaxValue);
        await Assert.That(native.OpenClipboard(Owner)).IsTrue();
        await Assert.That(native.OpenClipboard(0)).IsFalse();
        await Assert.That(native.CloseClipboard()).IsTrue();
        await Assert.That(native.EmptyClipboard()).IsTrue();
        await Assert.That(native.GetClipboardData(Format)).IsEqualTo((nint)Format);
        await Assert.That(native.SetClipboardData(Format, Owner)).IsEqualTo((nint)(Format + Owner));
        await Assert.That(native.IsClipboardFormatAvailable(Format)).IsTrue();
        await Assert.That(native.IsClipboardFormatAvailable(0)).IsFalse();
        await Assert.That(native.RegisterClipboardFormat("Unicode λ🙂")).IsEqualTo(Format);
        await Assert.That(native.RegisterClipboardFormat(string.Empty)).IsEqualTo(0U);
        await Assert.That(native.RegisterClipboardFormat(null!)).IsEqualTo(0U);
    }

    /// <summary>Exercises real Kernel32 allocation calls against process-owned memory.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task NativeGlobalMemoryRoundTrips()
    {
        var native = new WindowsClipboardNative();
        var memory = native.GlobalAlloc(AllocationFlags, BufferSize);
        await Assert.That(memory != 0).IsTrue();
        try
        {
            await Assert.That(native.GlobalSize(memory) >= BufferSize).IsTrue();
            var pointer = native.GlobalLock(memory);
            await Assert.That(pointer != 0).IsTrue();
            try
            {
                await Assert.That(Marshal.ReadInt32(pointer)).IsEqualTo(0);
                Marshal.WriteInt32(pointer, MemoryValue);
                await Assert.That(Marshal.ReadInt32(pointer)).IsEqualTo(MemoryValue);
            }
            finally
            {
                _ = native.GlobalUnlock(memory);
            }
        }
        finally
        {
            await Assert.That(native.GlobalFree(memory)).IsEqualTo(nint.Zero);
        }
    }

    /// <summary>Exercises the static facade in its own async context using simulated native operations.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task FacadeUsesIsolatedContext()
    {
        using var native = new FakeClipboardNative();
        native.SetText(FacadeText);
        ClipboardText.Context.Value = new(native);
        try
        {
            await Assert.That(ClipboardText.ReadText(0)).IsEqualTo(FacadeText);
            await Assert.That(ClipboardText.ReadForHistory(0)).IsEqualTo(FacadeText);
            const string Written = "safe fake write";
            native.Sequence = uint.MaxValue;
            await Assert.That(ClipboardText.WriteText(Owner, Written)).IsTrue();
            await Assert.That(ClipboardText.ReadForHistory(0)).IsNull();
            await Assert.That(ClipboardText.ReadText(0)).IsEqualTo(Written);
            native.Sequence = 0;
            await Assert.That(ClipboardText.ReadForHistory(0)).IsNull();
            native.Sequence = 1;
            await Assert.That(ClipboardText.ReadForHistory(0)).IsEqualTo(Written);
        }
        finally
        {
            ClipboardText.Context.Value = null;
        }
    }

    /// <summary>Resolves clipboard calls to test callbacks and memory calls to their actual safe memory exports.</summary>
    /// <param name="name">The export name.</param>
    /// <returns>The unmanaged address.</returns>
    private static unsafe nint ResolveStub(string name) => name switch
    {
        "GetClipboardSequenceNumber" => (nint)(delegate* unmanaged[Stdcall]<uint>)&Sequence,
        "OpenClipboard" => (nint)(delegate* unmanaged[Stdcall]<nint, int>)&Open,
        "CloseClipboard" or "EmptyClipboard" => (nint)(delegate* unmanaged[Stdcall]<int>)&Success,
        "GetClipboardData" => (nint)(delegate* unmanaged[Stdcall]<uint, nint>)&Get,
        "SetClipboardData" => (nint)(delegate* unmanaged[Stdcall]<uint, nint, nint>)&Set,
        "IsClipboardFormatAvailable" => (nint)(delegate* unmanaged[Stdcall]<uint, int>)&Available,
        "RegisterClipboardFormat" => (nint)(delegate* unmanaged[Stdcall]<char*, uint>)&Register,
        _ => NativeLibrary.GetExport(NativeLibrary.Load("kernel32.dll", typeof(NativeBindingTests).Assembly, DllImportSearchPath.System32), name),
    };

    /// <summary>Accepts only the simulated owner.</summary>
    /// <param name="owner">The passed owner.</param>
    /// <returns>Whether the simulated owner was passed.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Open(nint owner) => owner == Owner ? 1 : 0;

    /// <summary>Simulates a full-width revision.</summary>
    /// <returns>Maximum unsigned sequence.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Sequence() => uint.MaxValue;

    /// <summary>Returns native success.</summary>
    /// <returns>The success DWORD.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Success() => 1;

    /// <summary>Echoes a format as a native handle.</summary>
    /// <param name="format">The passed format.</param>
    /// <returns>The passed format as a handle.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Get(uint format) => (nint)format;

    /// <summary>Combines the two passed arguments.</summary>
    /// <param name="format">The passed format.</param>
    /// <param name="memory">The passed memory handle.</param>
    /// <returns>The sum of the arguments.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Set(uint format, nint memory) => memory + (nint)format;

    /// <summary>Accepts the simulated format.</summary>
    /// <param name="format">The passed format.</param>
    /// <returns>Whether the simulated format was passed.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Available(uint format) => format == Format ? 1 : 0;

    /// <summary>Checks that UTF-16 data reaches the unmanaged boundary intact.</summary>
    /// <param name="name">The pinned UTF-16 pointer.</param>
    /// <returns>The simulated format when the expected name is passed.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe uint Register(char* name) => (nint)name != 0 && new string(name) == "Unicode λ🙂" ? Format : 0;
}
