// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>Owns an AOT-compatible IAudioEndpointVolumeCallback reference.</summary>
internal sealed unsafe class AudioSignal : IDisposable
{
    /// <summary>The COM IUnknown identifier.</summary>
    private static readonly Guid UnknownId = new("00000000-0000-0000-C000-000000000046");

    /// <summary>The endpoint callback identifier.</summary>
    private static readonly Guid CallbackId = new("657804FA-D6AD-4496-8A60-352752AF4F89");

    /// <summary>Process-lifetime native method table.</summary>
    private static readonly nint Vtable = CreateVtable();

    /// <summary>The owner's native reference, or zero after disposal.</summary>
    private readonly Owner _owner;

    /// <summary>Initializes a new instance of the <see cref="AudioSignal"/> class.</summary>
    /// <param name="changed">Nonblocking notification action.</param>
    internal AudioSignal(Action changed)
        : this(changed, GCHandle.Alloc)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AudioSignal"/> class.</summary>
    /// <param name="changed">Nonblocking notification action.</param>
    /// <param name="allocate">Allocates a handle to callback state.</param>
    internal AudioSignal(Action changed, Func<object, GCHandle> allocate)
    {
        ArgumentNullException.ThrowIfNull(changed);
        _owner = new();
        var instance = (Instance*)NativeMemory.AllocZeroed((nuint)sizeof(Instance));
        try
        {
            instance->Initialize(Vtable, GCHandle.ToIntPtr(allocate(new State(changed))));
            _owner.Attach((nint)instance);
        }
        catch
        {
            NativeMemory.Free(instance);
            throw;
        }
    }

    /// <summary>Gets the borrowed interface pointer, valid while this instance owns it.</summary>
    internal nint Pointer => _owner.Pointer;

    /// <summary>Disables notifications and releases the owner's reference.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _owner.Dispose();

    /// <summary>Creates the process-lifetime COM method table.</summary>
    /// <returns>The native vtable address.</returns>
    private static nint CreateVtable()
    {
        const int MethodCount = 4;
        var table = (nint*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(AudioSignal), MethodCount * sizeof(nint));
        table[0] = (nint)(delegate* unmanaged[Stdcall]<Instance*, Guid*, nint*, int>)&QueryInterface;
        table[1] = (nint)(delegate* unmanaged[Stdcall]<Instance*, uint>)&AddRef;
        table[2] = (nint)(delegate* unmanaged[Stdcall]<Instance*, uint>)&Release;
        table[3] = (nint)(delegate* unmanaged[Stdcall]<Instance*, nint, int>)&OnNotify;
        return (nint)table;
    }

    /// <summary>Provides either supported COM interface.</summary>
    /// <param name="instance">The native instance.</param>
    /// <param name="id">Requested interface identifier.</param>
    /// <param name="result">Receives an owned reference.</param>
    /// <returns>A COM status code.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int QueryInterface(Instance* instance, Guid* id, nint* result)
    {
        const int PointerError = unchecked((int)0x80004003);
        const int NoInterface = unchecked((int)0x80004002);
        if ((nint)result == 0)
        {
            return PointerError;
        }

        *result = 0;
        if ((nint)id == 0)
        {
            return PointerError;
        }

        if (*id != UnknownId && *id != CallbackId)
        {
            return NoInterface;
        }

        _ = instance->AddReference();
        *result = (nint)instance;
        return 0;
    }

    /// <summary>Retains the native instance.</summary>
    /// <param name="instance">The native instance.</param>
    /// <returns>The new reference count.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint AddRef(Instance* instance) => (uint)instance->AddReference();

    /// <summary>Releases a COM reference.</summary>
    /// <param name="instance">The native instance.</param>
    /// <returns>The new reference count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Release(Instance* instance) => ReleaseCore(instance);

    /// <summary>Destroys the callback after its last reference.</summary>
    /// <param name="instance">The native instance.</param>
    /// <returns>The new reference count.</returns>
    private static uint ReleaseCore(Instance* instance)
    {
        var references = instance->ReleaseReference();
        if (references == 0)
        {
            instance->FreeState();
            NativeMemory.Free(instance);
        }

        return (uint)references;
    }

    /// <summary>Wakes the owner without retaining the native notification.</summary>
    /// <param name="instance">The native instance.</param>
    /// <param name="notification">Borrowed notification payload.</param>
    /// <returns>A COM status indicating whether the wake action completed.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnNotify(Instance* instance, nint notification)
    {
        try
        {
            instance->ManagedState.Notify();
        }
        catch (Exception)
        {
            return unchecked((int)0x80004005);
        }

        return 0;
    }

    /// <summary>The native COM instance layout.</summary>
    [StructLayout(LayoutKind.Explicit)]
    private struct Instance
    {
        /// <summary>Offset of the reference count within the instance.</summary>
        private const int ReferenceOffset = 8;

        /// <summary>Offset of the managed state handle within the instance.</summary>
        private const int StateOffset = 16;

        /// <summary>The outstanding COM reference count.</summary>
        [FieldOffset(ReferenceOffset)]
        private int _references;

        /// <summary>A GC handle to the callback state.</summary>
        [FieldOffset(StateOffset)]
        private nint _state;

        /// <summary>Gets or sets the COM method table.</summary>
        [field: FieldOffset(0)]
        internal nint Table { get; set; }

        /// <summary>Gets the managed callback state.</summary>
        internal readonly State ManagedState => (State)GCHandle.FromIntPtr(_state).Target!;

        /// <summary>Releases the managed state handle.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal readonly void FreeState() => GCHandle.FromIntPtr(_state).Free();

        /// <summary>Initializes the COM instance layout.</summary>
        /// <param name="table">The callback method table.</param>
        /// <param name="state">The managed state handle.</param>
        internal void Initialize(nint table, nint state)
        {
            Table = table;
            _state = state;
            Volatile.Write(ref _references, 1);
        }

        /// <summary>Increments the reference count.</summary>
        /// <returns>The new count.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int AddReference() => Interlocked.Increment(ref _references);

        /// <summary>Decrements the reference count.</summary>
        /// <returns>The new count.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int ReleaseReference() => Interlocked.Decrement(ref _references);
    }

    /// <summary>Holds the managed action for the native lifetime.</summary>
    /// <param name="changed">Initial wake action.</param>
    private sealed class State(Action changed)
    {
        /// <summary>The action, cleared when the owner disposes.</summary>
        private Action? _changed = changed;

        /// <summary>Calls the current wake action.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Notify() => Volatile.Read(ref _changed)?.Invoke();

        /// <summary>Disables future notifications.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Disable() => _ = Interlocked.Exchange(ref _changed, null);
    }

    /// <summary>Owns the initial native reference, including during finalization.</summary>
    private sealed class Owner : SafeHandle
    {
        /// <summary>Initializes a new instance of the <see cref="Owner"/> class.</summary>
        internal Owner()
            : base(0, true)
        {
        }

        /// <summary>Gets whether the native reference is absent.</summary>
        public override bool IsInvalid => handle == 0;

        /// <summary>Gets the borrowed pointer while this owner remains open.</summary>
        internal nint Pointer => IsClosed ? 0 : handle;

        /// <summary>Adopts the initialized native reference.</summary>
        /// <param name="pointer">Owned callback pointer.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Attach(nint pointer) => SetHandle(pointer);

        /// <summary>Disables the action and releases the owner's reference.</summary>
        /// <returns>Always true.</returns>
        protected override bool ReleaseHandle()
        {
            var instance = (Instance*)handle;
            instance->ManagedState.Disable();
            _ = ReleaseCore(instance);
            return true;
        }
    }
}
