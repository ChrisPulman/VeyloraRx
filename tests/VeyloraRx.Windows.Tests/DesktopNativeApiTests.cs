// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies COM ABI and keyboard encoding without sending a shortcut.</summary>
public sealed class DesktopNativeApiTests
{
    /// <summary>Defines keyboard buffer capacity.</summary>
    private const int BufferCapacity = 240;

    /// <summary>Defines 64-bit INPUT size.</summary>
    private const int WideSize = 40;

    /// <summary>Defines 32-bit INPUT size.</summary>
    private const int NarrowSize = 28;

    /// <summary>Defines a 64-bit pointer.</summary>
    private const int WidePointer = 8;

    /// <summary>Defines a 32-bit pointer.</summary>
    private const int NarrowPointer = 4;

    /// <summary>Defines native key flags offset.</summary>
    private const int FlagsOffset = 4;

    /// <summary>Defines an example key.</summary>
    private const ushort ExampleKey = 0x44;

    /// <summary>Defines release flags.</summary>
    private const uint ReleaseFlags = 2;

    /// <summary>Defines extended release flags.</summary>
    private const uint ExtendedReleaseFlags = 3;

    /// <summary>Defines the COM vtable size.</summary>
    private const int SlotCount = 6;

    /// <summary>Defines IUnknown release.</summary>
    private const int ReleaseSlot = 2;

    /// <summary>Defines the membership query.</summary>
    private const int CurrentSlot = 3;

    /// <summary>Defines the desktop identity query.</summary>
    private const int DesktopSlot = 4;

    /// <summary>Defines the desktop move method.</summary>
    private const int MoveSlot = 5;

    /// <summary>Defines a distinctive fake desktop identity.</summary>
    private static readonly Guid _desktopIdentity = new("0B9C94AF-4F91-4C04-A0AE-794B54EE2D84");

    /// <summary>Checks native INPUT alignment for both supported pointer widths.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EncodesKeyboardInputs()
    {
        var key = new DesktopKey(0, false, false);
        DesktopKey[] keys =
        [
            key with { VirtualKey = ExampleKey }, key with { VirtualKey = ExampleKey, KeyUp = true },
            key with { VirtualKey = ExampleKey, Extended = true }, key with { VirtualKey = ExampleKey, KeyUp = true, Extended = true },
        ];
        var buffer = new byte[BufferCapacity];
        await Assert.That(DesktopNativeApi.EncodeInputs(keys, buffer, WidePointer)).IsEqualTo(WideSize);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer)).IsEqualTo(1U);
        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(WidePointer))).IsEqualTo(ExampleKey);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(WideSize + WidePointer + FlagsOffset))).IsEqualTo(ReleaseFlags);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan((WideSize * CurrentSlot) + WidePointer + FlagsOffset))).IsEqualTo(ExtendedReleaseFlags);
        await Assert.That(DesktopNativeApi.EncodeInputs(keys, buffer, NarrowPointer)).IsEqualTo(NarrowSize);
        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(NarrowPointer))).IsEqualTo(ExampleKey);
    }

    /// <summary>Checks typed COM vtable calls against an in-memory fake object.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CallsDocumentedComSlots()
    {
        foreach (var result in ProbeComSlots())
        {
            await Assert.That(result).IsTrue();
        }
    }

    /// <summary>Checks real read-only Windows COM activation on an STA thread.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OpensDocumentedManager()
    {
        var completion = new TaskCompletionSource<bool[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(ProbeWindows());
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var results = await completion.Task;
        for (var index = 0; index < results.Length; index++)
        {
            await Assert.That(results[index]).IsTrue().Because($"COM desktop probe check {index} must succeed");
        }
    }

    /// <summary>Builds a fake COM object with the documented IUnknown-derived ABI.</summary>
    /// <returns>The ABI contract results.</returns>
    private static unsafe bool[] ProbeComSlots()
    {
        nint* slots = stackalloc nint[SlotCount];
        slots[ReleaseSlot] = (nint)(delegate* unmanaged[Stdcall]<nint, uint>)&Release;
        slots[CurrentSlot] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, int*, int>)&Current;
        slots[DesktopSlot] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, Guid*, int>)&GetDesktop;
        slots[MoveSlot] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, Guid*, int>)&Move;
        nint* instance = stackalloc nint[ReleaseSlot];
        instance[0] = (nint)slots;
        instance[1] = 0;
        var api = new DesktopNativeApi();
        var membership = api.IsCurrent((nint)instance, 1, out var current);
        var identity = api.GetDesktop((nint)instance, 1, out var desktop);
        var moved = api.Move((nint)instance, 1, in desktop);
        api.Release((nint)instance);
        return [membership == 0, current == 1, identity == 0, desktop == _desktopIdentity, moved == 0, instance[1] == 1];
    }

    /// <summary>Checks real activation and empty input submission only.</summary>
    /// <returns>The Windows read-only contract results.</returns>
    private static bool[] ProbeWindows()
    {
        using var service = new VirtualDesktops();
        using var layouts = new WindowLayouts();
        var api = new DesktopNativeApi();
        var initialized = api.InitializeApartment();
        try
        {
            var created = api.CreateManager(out var manager);
            try
            {
                if (manager == 0)
                {
                    return [false];
                }

                // Windows assigns a desktop ID asynchronously to an application window. Keep it zero-sized and inactive.
                const uint VisiblePopup = 0x90000000;
                const uint InactiveAppWindow = 0x08040000;
                const int RegistrationTimeout = 10_000;
                var window = SafeNativeMethods.CreateWindowExW(InactiveAppWindow, "STATIC", "VeyloraRx desktop identity", VisiblePopup, 0, 0, 0, 0, 0, 0, 0, 0);
                try
                {
                    var desktop = Guid.Empty;
                    var identified = SpinWait.SpinUntil(() => api.GetDesktop(manager, window, out desktop) >= 0 && desktop != Guid.Empty, RegistrationTimeout);
                    var membership = api.IsCurrent(manager, window, out var current);
                    return
                    [
                        window != 0, initialized >= 0, created >= 0, service.IsCurrent(0), layouts.Undo() == 0, membership >= 0, current != 0, identified,
                        desktop != Guid.Empty, service.IsKnownCurrent(window), api.SendInputs([]) == 0, api.GetProcessId(0) == 0, api.KeyState(0) == 0,
                    ];
                }
                finally
                {
                    _ = SafeNativeMethods.DestroyWindow(window);
                }
            }
            finally
            {
                if (manager != 0)
                {
                    api.Release(manager);
                }
            }
        }
        finally
        {
            api.UninitializeApartment();
        }
    }

    /// <summary>Releases the fake COM object.</summary>
    /// <param name="instance">The fake object pointer.</param>
    /// <returns>The remaining fake reference count.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe uint Release(nint instance)
    {
        ((nint*)instance)[1]++;
        return 0;
    }

    /// <summary>Returns fake desktop membership.</summary>
    /// <param name="instance">The fake object.</param>
    /// <param name="window">The fake window.</param>
    /// <param name="current">The result pointer.</param>
    /// <returns>A success HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe int Current(nint instance, nint window, int* current)
    {
        *current = 1;
        return 0;
    }

    /// <summary>Returns a fake desktop identity.</summary>
    /// <param name="instance">The fake object.</param>
    /// <param name="window">The fake window.</param>
    /// <param name="desktop">The result pointer.</param>
    /// <returns>A success HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe int GetDesktop(nint instance, nint window, Guid* desktop)
    {
        *desktop = _desktopIdentity;
        return 0;
    }

    /// <summary>Accepts a fake move without touching Windows.</summary>
    /// <param name="instance">The fake object.</param>
    /// <param name="window">The fake window.</param>
    /// <param name="desktop">The fake desktop.</param>
    /// <returns>A success HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe int Move(nint instance, nint window, Guid* desktop) => *desktop == _desktopIdentity && window == 1 ? 0 : -1;
}
