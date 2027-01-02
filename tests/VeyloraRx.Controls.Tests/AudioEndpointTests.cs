// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Controls.Tests;

/// <summary>Exercises real read-only activation and controlled native COM vtables.</summary>
[System.Diagnostics.DebuggerDisplay("Audio endpoint tests")]
public sealed class AudioEndpointTests
{
    /// <summary>The fake identity.</summary>
    private const string Identity = "fake-endpoint";

    /// <summary>The borrowed callback pointer.</summary>
    private const int Callback = 123;

    /// <summary>The observed fake percent.</summary>
    private const int FakePercent = 42;

    /// <summary>The full percent scale.</summary>
    private const int FullPercent = 100;

    /// <summary>The count of two references.</summary>
    private const int TwoReferences = 2;

    /// <summary>The count of three references.</summary>
    private const int ThreeReferences = 3;

    /// <summary>The count of four references.</summary>
    private const int FourReferences = 4;

    /// <summary>Expected apartment, COM release and task-memory cleanup for each activation failure.</summary>
    private static readonly (int Uninitialized, int Released, int Freed)[] ActivationCleanup =
    [
        (0, 0, 0), (0, 0, 0), (1, 0, 0), (1, 1, 0),
        (1, 1, 0), (1, TwoReferences, 0), (1, TwoReferences, 1), (1, TwoReferences, 1),
        (1, TwoReferences, 1), (1, ThreeReferences, 1),
    ];

    /// <summary>The injected failing operation.</summary>
    private enum Fault
    {
        /// <summary>No injected failure.</summary>
        None = 0,
        /// <summary>COM initialization failure.</summary>
        Initialize = 1,
        /// <summary>COM creation failure.</summary>
        Create = 2,
        /// <summary>Default lookup failure.</summary>
        Default = 3,
        /// <summary>Identity lookup failure.</summary>
        Id = 4,
        /// <summary>Volume activation failure.</summary>
        Activate = 5,
        /// <summary>Scalar read failure.</summary>
        Scalar = 6,
        /// <summary>Mute read failure.</summary>
        Muted = 7,
        /// <summary>Mute write failure.</summary>
        Mute = 8,
        /// <summary>Increment failure.</summary>
        Up = 9,
        /// <summary>Decrement failure.</summary>
        Down = 10,
        /// <summary>Registration failure.</summary>
        Subscribe = 11,
        /// <summary>Unregistration failure.</summary>
        Unsubscribe = 12,
    }

    /// <summary>Verifies the SDK slots and command arguments without changing a physical device.</summary>
    /// <param name="input">Use the capture flow.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NativeSlotsAndOwnership(bool input)
    {
        using var native = new FakeAudioCom { ExpectedFlow = input ? 1 : 0 };
        var endpoint = AudioEndpoint.Open(native, input);
        var id = endpoint.Id;
        var first = endpoint.Read();
        native.Scalar = -1;
        native.Muted = 1;
        var lower = endpoint.Read();
        native.Scalar = TwoReferences;
        var upper = endpoint.Read();
        endpoint.Apply(AudioChange.Mute);
        endpoint.Apply(AudioChange.Unmute);
        endpoint.Apply(AudioChange.Louder);
        endpoint.Apply(AudioChange.Quieter);
        endpoint.Subscribe(Callback);
        endpoint.Unsubscribe(Callback);
        var invalid = Capture(() => endpoint.Apply((AudioChange)int.MaxValue));
        Exception? wrongThread = null;
        var thread = new Thread(() => wrongThread = Capture(endpoint.Dispose));
        thread.Start();
        thread.Join();
        endpoint.Dispose();
        endpoint.Dispose();
        var disposed = Capture(() => endpoint.Read());
        await Assert.That(id).IsEqualTo(Identity);
        await Assert.That(first).IsEqualTo((FakePercent, false));
        await Assert.That(lower).IsEqualTo((0, true));
        await Assert.That(upper).IsEqualTo((FullPercent, true));
        await Assert.That(native.Commands).IsEqualTo("mute:1;mute:0;up;down;subscribe:123;unsubscribe:123;");
        await Assert.That(native.ValidArguments).IsTrue();
        await Assert.That(native.Releases).IsEqualTo(ThreeReferences);
        await Assert.That(native.Frees).IsEqualTo(1);
        await Assert.That(native.Uninitializes).IsEqualTo(1);
        await Assert.That(native.InitializingThread).IsEqualTo(native.UninitializingThread);
        await Assert.That(invalid).IsTypeOf<ArgumentOutOfRangeException>();
        await Assert.That(wrongThread).IsTypeOf<InvalidOperationException>();
        await Assert.That(disposed).IsTypeOf<ObjectDisposedException>();
    }

    /// <summary>Verifies all failing HRESULTs propagate and partially acquired resources are released.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FailedActivationAndOperations()
    {
        var observed = new List<(Exception? Error, int Initialized, int Released, int Freed)>();
        foreach (var failure in new[] { Fault.Initialize, Fault.Create, Fault.Default, Fault.Id, Fault.Activate })
        {
            foreach (var partial in new[] { false, true })
            {
                using var native = new FakeAudioCom { Failure = failure, PartialFailure = partial };
                var error = Capture(() => AudioEndpoint.Open(native));
                observed.Add((error, native.Uninitializes, native.Releases, native.Frees));
            }
        }

        foreach (var result in observed)
        {
            await Assert.That(result.Error).IsTypeOf<Win32Exception>();
            await Assert.That(((Win32Exception)result.Error!).NativeErrorCode).IsEqualTo(FakeAudioCom.Failed);
        }

        for (var index = 0; index < observed.Count; index++)
        {
            var result = observed[index];
            await Assert.That((result.Initialized, result.Released, result.Freed)).IsEqualTo(ActivationCleanup[index]);
        }
    }

    /// <summary>Verifies each native endpoint operation propagates failed HRESULTs.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FailedEndpointOperations()
    {
        using var operations = new FakeAudioCom();
        var endpoint = AudioEndpoint.Open(operations);
        var errors = new List<Exception?>();
        foreach (var failure in new[] { Fault.Scalar, Fault.Muted, Fault.Mute, Fault.Up, Fault.Down, Fault.Subscribe, Fault.Unsubscribe })
        {
            operations.Failure = failure;
            errors.Add(Capture(() =>
            {
                switch (failure)
                {
                    case Fault.Scalar or Fault.Muted:
                    {
                        _ = endpoint.Read();
                        break;
                    }

                    case Fault.Mute:
                    {
                        endpoint.Apply(AudioChange.Mute);
                        break;
                    }

                    case Fault.Up:
                    {
                        endpoint.Apply(AudioChange.Louder);
                        break;
                    }

                    case Fault.Down:
                    {
                        endpoint.Apply(AudioChange.Quieter);
                        break;
                    }

                    case Fault.Subscribe:
                    {
                        endpoint.Subscribe(Callback);
                        break;
                    }

                    default:
                    {
                        endpoint.Unsubscribe(Callback);
                        break;
                    }
                }
            }));
        }

        endpoint.Dispose();
        foreach (var error in errors)
        {
            await Assert.That(error).IsTypeOf<Win32Exception>();
            await Assert.That(((Win32Exception)error!).NativeErrorCode).IsEqualTo(FakeAudioCom.Failed);
        }
    }

    /// <summary>Verifies replacement checks balance the COM apartment on every outcome.</summary>
    /// <param name="input">Use the capture flow.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReplacementIdentityAndFailures(bool input)
    {
        using var native = new FakeAudioCom { ExpectedFlow = input ? 1 : 0 };
        var same = AudioEndpoint.IsCurrent(Identity, native, input);
        var different = AudioEndpoint.IsCurrent("other", native, input);
        var failures = new List<(Exception? Error, int Uninitialized)>();
        foreach (var fault in new[] { Fault.Initialize, Fault.Create, Fault.Default, Fault.Id })
        {
            using var failed = new FakeAudioCom { Failure = fault };
            failures.Add((Capture(() => AudioEndpoint.IsCurrent(Identity, failed)), failed.Uninitializes));
        }

        await Assert.That(native.ValidArguments).IsTrue();
        await Assert.That(same).IsTrue();
        await Assert.That(different).IsFalse();
        await Assert.That(native.Releases).IsEqualTo(FourReferences);
        await Assert.That(native.Uninitializes).IsEqualTo(TwoReferences);
        await Assert.That(native.Frees).IsEqualTo(TwoReferences);
        foreach (var failure in failures)
        {
            await Assert.That(failure.Error).IsTypeOf<Win32Exception>();
        }

        await Assert.That(failures[0].Uninitialized).IsEqualTo(0);
        for (var index = 1; index < failures.Count; index++)
        {
            await Assert.That(failures[index].Uninitialized).IsEqualTo(1);
        }
    }

    /// <summary>Checks identity lookup independently of successful volume activation.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task UnmatchedEndpointIdentity()
    {
        var matched = false;
        Win32Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                matched = AudioEndpoint.IsCurrent(string.Empty);
            }
            catch (Win32Exception error)
            {
                failure = error;
            }
        });
        worker.Start();
        worker.Join();
        await Assert.That(matched).IsFalse();
        await Assert.That(failure is null || failure.NativeErrorCode < 0).IsTrue();
    }

    /// <summary>Opens and reads the real endpoint solely on an isolated MTA worker.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RealEndpointReadOnly()
    {
        Exception? error = null;
        var percent = 0;
        var hasIdentity = false;
        var current = false;
        var worker = new Thread(() =>
        {
            try
            {
                using var endpoint = AudioEndpoint.Open();
                hasIdentity = endpoint.Id.Length != 0;
                percent = endpoint.Read().Percent;
                current = AudioEndpoint.IsCurrent(endpoint.Id);
            }
            catch (Win32Exception exception)
            {
                error = exception;
            }
        });
        worker.Start();
        worker.Join();
        if (error is not null)
        {
            await Assert.That(((Win32Exception)error).NativeErrorCode < 0).IsTrue();
            return;
        }

        await Assert.That(hasIdentity).IsTrue();
        await Assert.That(percent is >= 0 and <= FullPercent).IsTrue();
        await Assert.That(current).IsTrue();
    }

    /// <summary>Captures expected synchronous failures before asynchronous assertions.</summary>
    /// <param name="action">The operation.</param>
    /// <returns>The observed exception.</returns>
    private static Exception? Capture(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <summary>Owns native fake vtables with the exact Windows SDK signatures.</summary>
    private sealed unsafe class FakeAudioCom : IAudioComRuntime, IDisposable
    {
        /// <summary>The deterministic HRESULT.</summary>
        internal const int Failed = unchecked((int)0x80070490);

        /// <summary>The GC root borrowed by unmanaged callbacks.</summary>
        private readonly GCHandle _handle;

        /// <summary>The enumerator allocation.</summary>
        private readonly nint _enumerator;

        /// <summary>The device allocation.</summary>
        private readonly nint _device;

        /// <summary>The endpoint allocation.</summary>
        private readonly nint _volume;

        /// <summary>Initializes a new instance of the <see cref="FakeAudioCom"/> class.</summary>
        internal FakeAudioCom()
        {
            _handle = GCHandle.Alloc(this);
            _enumerator = Allocate();
            _device = Allocate();
            _volume = Allocate();
            Table(_enumerator)[4] = (nint)(delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)&Default;
            Table(_device)[3] = (nint)(delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)&Activate;
            Table(_device)[5] = (nint)(delegate* unmanaged[Stdcall]<nint, nint*, int>)&GetId;
            Table(_volume)[9] = (nint)(delegate* unmanaged[Stdcall]<nint, float*, int>)&GetScalar;
            Table(_volume)[15] = (nint)(delegate* unmanaged[Stdcall]<nint, int*, int>)&GetMuted;
            Table(_volume)[14] = (nint)(delegate* unmanaged[Stdcall]<nint, int, nint, int>)&SetMuted;
            Table(_volume)[17] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, int>)&Up;
            Table(_volume)[18] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, int>)&Down;
            Table(_volume)[3] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, int>)&Subscribe;
            Table(_volume)[4] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, int>)&Unsubscribe;
        }

        /// <summary>Gets or sets the injected error.</summary>
        internal Fault Failure { get; set; }

        /// <summary>Gets the expected direction requested by the native caller.</summary>
        internal int ExpectedFlow { get; init; }

        /// <summary>Gets or sets whether errors return a partial pointer.</summary>
        internal bool PartialFailure { get; set; }

        /// <summary>Gets or sets the observed scalar.</summary>
        internal float Scalar { get; set; } = 0.42F;

        /// <summary>Gets or sets the native BOOL.</summary>
        internal int Muted { get; set; }

        /// <summary>Gets recorded commands.</summary>
        internal string Commands { get; private set; } = string.Empty;

        /// <summary>Gets a value indicating whether all native arguments match the SDK.</summary>
        internal bool ValidArguments { get; private set; } = true;

        /// <summary>Gets the release count.</summary>
        internal int Releases { get; private set; }

        /// <summary>Gets the task-memory free count.</summary>
        internal int Frees { get; private set; }

        /// <summary>Gets the uninitialization count.</summary>
        internal int Uninitializes { get; private set; }

        /// <summary>Gets the apartment owner.</summary>
        internal int InitializingThread { get; private set; }

        /// <summary>Gets the cleanup owner.</summary>
        internal int UninitializingThread { get; private set; }

        /// <inheritdoc/>
        public int Initialize()
        {
            InitializingThread = Environment.CurrentManagedThreadId;
            return Result(Fault.Initialize);
        }

        /// <inheritdoc/>
        public void Uninitialize()
        {
            Uninitializes++;
            UninitializingThread = Environment.CurrentManagedThreadId;
        }

        /// <inheritdoc/>
        public int CreateEnumerator(out nint enumerator)
        {
            enumerator = Pointer(Fault.Create, _enumerator);
            return Result(Fault.Create);
        }

        /// <inheritdoc/>
        public void Free(nint pointer)
        {
            Frees++;
            AudioComRuntime.Instance.Free(pointer);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            foreach (var pointer in new[] { _enumerator, _device, _volume })
            {
                NativeMemory.Free(Table(pointer));
                NativeMemory.Free((void*)pointer);
            }

            _handle.Free();
        }

        /// <summary>Gets a vtable.</summary>
        /// <param name="pointer">The interface.</param>
        /// <returns>The vtable.</returns>
        private static nint* Table(nint pointer) => *(nint**)pointer;

        /// <summary>Gets the rooted fake state.</summary>
        /// <param name="self">The interface.</param>
        /// <returns>The fake.</returns>
        private static FakeAudioCom State(nint self) => (FakeAudioCom)GCHandle.FromIntPtr(((nint*)self)[1]).Target!;

        /// <summary>Records IUnknown::Release.</summary>
        /// <param name="self">The interface.</param>
        /// <returns>The reference count.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static uint Release(nint self)
        {
            State(self).Releases++;
            return 0;
        }

        /// <summary>Implements default endpoint lookup.</summary>
        /// <param name="self">The enumerator.</param>
        /// <param name="flow">The render flow.</param>
        /// <param name="role">The multimedia role.</param>
        /// <param name="device">The owned device.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Default(nint self, int flow, int role, nint* device)
        {
            var state = State(self);
            state.ValidArguments &= flow == state.ExpectedFlow && role == 1;
            *device = state.Pointer(Fault.Default, state._device);
            return state.Result(Fault.Default);
        }

        /// <summary>Implements interface activation.</summary>
        /// <param name="self">The device.</param>
        /// <param name="iid">The volume interface identity.</param>
        /// <param name="context">The activation context.</param>
        /// <param name="parameters">Null parameters.</param>
        /// <param name="volume">The owned volume.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Activate(nint self, Guid* iid, uint context, nint parameters, nint* volume)
        {
            var state = State(self);
            const uint ActivationContext = 23;
            state.ValidArguments &= *iid == new Guid("5CDF2C82-841E-4546-9722-0CF74078229A") && context == ActivationContext && parameters == 0;
            *volume = state.Pointer(Fault.Activate, state._volume);
            return state.Result(Fault.Activate);
        }

        /// <summary>Implements endpoint identity lookup.</summary>
        /// <param name="self">The device.</param>
        /// <param name="id">The task-allocated string.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetId(nint self, nint* id)
        {
            *id = Marshal.StringToCoTaskMemUni(Identity);
            return State(self).Result(Fault.Id);
        }

        /// <summary>Implements scalar observation.</summary>
        /// <param name="self">The volume.</param>
        /// <param name="scalar">The scalar.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetScalar(nint self, float* scalar)
        {
            *scalar = State(self).Scalar;
            return State(self).Result(Fault.Scalar);
        }

        /// <summary>Implements mute observation.</summary>
        /// <param name="self">The volume.</param>
        /// <param name="muted">The native BOOL.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int GetMuted(nint self, int* muted)
        {
            *muted = State(self).Muted;
            return State(self).Result(Fault.Muted);
        }

        /// <summary>Implements mute writes against the fake only.</summary>
        /// <param name="self">The volume.</param>
        /// <param name="muted">The native BOOL.</param>
        /// <param name="context">The event context.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int SetMuted(nint self, int muted, nint context)
        {
            var state = State(self);
            state.ValidArguments &= context == 0;
            state.Commands += $"mute:{muted};";
            return state.Result(Fault.Mute);
        }

        /// <summary>Implements a fake volume increment.</summary>
        /// <param name="self">The volume.</param>
        /// <param name="context">The event context.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Up(nint self, nint context)
        {
            var state = State(self);
            state.ValidArguments &= context == 0;
            state.Commands += "up;";
            return state.Result(Fault.Up);
        }

        /// <summary>Implements a fake volume decrement.</summary>
        /// <param name="self">The volume.</param>
        /// <param name="context">The event context.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Down(nint self, nint context)
        {
            var state = State(self);
            state.ValidArguments &= context == 0;
            state.Commands += "down;";
            return state.Result(Fault.Down);
        }

        /// <summary>Records fake notification registration.</summary>
        /// <param name="self">The volume.</param>
        /// <param name="callback">The borrowed pointer.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Subscribe(nint self, nint callback)
        {
            var state = State(self);
            state.Commands += $"subscribe:{callback};";
            return state.Result(Fault.Subscribe);
        }

        /// <summary>Records fake notification removal.</summary>
        /// <param name="self">The volume.</param>
        /// <param name="callback">The borrowed pointer.</param>
        /// <returns>The HRESULT.</returns>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Unsubscribe(nint self, nint callback)
        {
            var state = State(self);
            state.Commands += $"unsubscribe:{callback};";
            return state.Result(Fault.Unsubscribe);
        }

        /// <summary>Allocates one fake interface and its vtable.</summary>
        /// <returns>The interface pointer.</returns>
        private nint Allocate()
        {
            const int InterfaceWords = 2;
            const int SlotCount = 19;
            var pointer = (nint*)NativeMemory.AllocZeroed(InterfaceWords, (nuint)sizeof(nint));
            pointer[0] = (nint)NativeMemory.AllocZeroed(SlotCount, (nuint)sizeof(nint));
            pointer[1] = GCHandle.ToIntPtr(_handle);
            Table((nint)pointer)[2] = (nint)(delegate* unmanaged[Stdcall]<nint, uint>)&Release;
            return (nint)pointer;
        }

        /// <summary>Returns the injected status.</summary>
        /// <param name="fault">The operation.</param>
        /// <returns>The HRESULT.</returns>
        private int Result(Fault fault) => Failure == fault ? Failed : 1;

        /// <summary>Returns a full or partially acquired interface.</summary>
        /// <param name="fault">The operation.</param>
        /// <param name="pointer">The interface.</param>
        /// <returns>The simulated output.</returns>
        private nint Pointer(Fault fault, nint pointer) => Failure == fault && !PartialFailure ? 0 : pointer;
    }
}
