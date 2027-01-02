// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace VeyloraRx.Controls;

/// <summary>Owns the default multimedia endpoint on its creating COM worker.</summary>
[System.Diagnostics.DebuggerDisplay("{Id}")]
public sealed class AudioEndpoint : IAudioEndpoint
{
    /// <summary>The percent scale.</summary>
    private const int PercentScale = 100;

    /// <summary>The CLSCTX_ALL activation context.</summary>
    private const uint ActivationContext = 23;

    /// <summary>The native boundary.</summary>
    private readonly IAudioComRuntime _runtime;

    /// <summary>The owning managed worker.</summary>
    private readonly int _thread = Environment.CurrentManagedThreadId;

    /// <summary>The owned IAudioEndpointVolume pointer.</summary>
    private readonly AudioVolumeHandle _volume;

    /// <summary>Initializes a new instance of the <see cref="AudioEndpoint"/> class.</summary>
    /// <param name="runtime">The initialized runtime.</param>
    /// <param name="volume">The owned volume interface.</param>
    /// <param name="id">The endpoint identity.</param>
    private AudioEndpoint(IAudioComRuntime runtime, nint volume, string id)
    {
        _runtime = runtime;
        _volume = new(volume);
        Id = id;
    }

    /// <inheritdoc/>
    public string Id { get; }

    /// <summary>Opens the current multimedia output on the calling worker, which must also dispose it.</summary>
    /// <returns>An owned endpoint.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAudioEndpoint Open() => Open(false);

    /// <summary>Opens one default multimedia endpoint without creating an audio stream.</summary>
    /// <param name="input">Use capture instead of playback.</param>
    /// <returns>An owned endpoint.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAudioEndpoint Open(bool input) => Open(AudioComRuntime.Instance, input);

    /// <summary>Checks whether the current multimedia output still has the supplied identity.</summary>
    /// <param name="id">The previous endpoint identity.</param>
    /// <returns>Whether the endpoint is still current.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsCurrent(string id) => IsCurrent(id, false);

    /// <summary>Checks the current default for the requested direction.</summary>
    /// <param name="id">Previously observed endpoint.</param>
    /// <param name="input">Use capture instead of playback.</param>
    /// <returns>Whether the device is still the default.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsCurrent(string id, bool input) => IsCurrent(id, AudioComRuntime.Instance, input);

    /// <inheritdoc/>
    public unsafe (int Percent, bool Muted) Read()
    {
        VerifyAccess();
        var volume = _volume.Acquire();
        try
        {
            Unsafe.SkipInit(out float scalar);
            Unsafe.SkipInit(out int muted);

            // endpointvolume.h: GetMasterVolumeLevelScalar is slot 9; GetMute is slot 15.
            Check(((delegate* unmanaged[Stdcall]<nint, float*, int>)Table(volume)[9])(volume, &scalar));
            Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Table(volume)[15])(volume, &muted));
            return ((int)MathF.Round(Math.Clamp(scalar, 0, 1) * PercentScale), muted != 0);
        }
        finally
        {
            _volume.DangerousRelease();
        }
    }

    /// <inheritdoc/>
    public unsafe void Apply(AudioChange change)
    {
        VerifyAccess();
        var volume = _volume.Acquire();
        try
        {
            int result;

            // endpointvolume.h: SetMute=14, VolumeStepUp=17, VolumeStepDown=18.
            switch (change)
            {
                case AudioChange.Mute:
                {
                    result = ((delegate* unmanaged[Stdcall]<nint, int, nint, int>)Table(volume)[14])(volume, 1, 0);
                    break;
                }

                case AudioChange.Unmute:
                {
                    result = ((delegate* unmanaged[Stdcall]<nint, int, nint, int>)Table(volume)[14])(volume, 0, 0);
                    break;
                }

                case AudioChange.Louder:
                {
                    result = ((delegate* unmanaged[Stdcall]<nint, nint, int>)Table(volume)[17])(volume, 0);
                    break;
                }

                case AudioChange.Quieter:
                {
                    result = ((delegate* unmanaged[Stdcall]<nint, nint, int>)Table(volume)[18])(volume, 0);
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(change));
            }

            Check(result);
        }
        finally
        {
            _volume.DangerousRelease();
        }
    }

    /// <inheritdoc/>
    public unsafe void Subscribe(nint callback)
    {
        VerifyAccess();
        var volume = _volume.Acquire();
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Table(volume)[3])(volume, callback));
        }
        finally
        {
            _volume.DangerousRelease();
        }
    }

    /// <inheritdoc/>
    public unsafe void Unsubscribe(nint callback)
    {
        VerifyAccess();
        var volume = _volume.Acquire();
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Table(volume)[4])(volume, callback));
        }
        finally
        {
            _volume.DangerousRelease();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        VerifyThread();
        if (_volume.IsClosed)
        {
            return;
        }

        _volume.Dispose();
        _runtime.Uninitialize();
    }

    /// <summary>Opens through an injectable native activation boundary.</summary>
    /// <param name="runtime">The COM runtime.</param>
    /// <param name="input">Use capture instead of playback.</param>
    /// <returns>An owned endpoint.</returns>
    internal static unsafe AudioEndpoint Open(IAudioComRuntime runtime, bool input = false)
    {
        Check(runtime.Initialize());
        try
        {
            var device = DefaultDevice(runtime, input);
            try
            {
                var id = ReadId(device, runtime);
                var volume = nint.Zero;
                var iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");

                // mmdeviceapi.h: IMMDevice::Activate is slot 3.
                var result = ((delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)Table(device)[3])(device, &iid, ActivationContext, 0, &volume);
                if (result < 0)
                {
                    Release(volume);
                    Check(result);
                }

                return new(runtime, volume, id);
            }
            finally
            {
                Release(device);
            }
        }
        catch
        {
            runtime.Uninitialize();
            throw;
        }
    }

    /// <summary>Checks identity through a native boundary.</summary>
    /// <param name="id">The previous endpoint identity.</param>
    /// <param name="runtime">The COM runtime.</param>
    /// <param name="input">Use capture instead of playback.</param>
    /// <returns>Whether the endpoint is current.</returns>
    internal static bool IsCurrent(string id, IAudioComRuntime runtime, bool input = false)
    {
        Check(runtime.Initialize());
        try
        {
            var device = DefaultDevice(runtime, input);
            try
            {
                return string.Equals(id, ReadId(device, runtime), StringComparison.Ordinal);
            }
            finally
            {
                Release(device);
            }
        }
        finally
        {
            runtime.Uninitialize();
        }
    }

    /// <summary>Throws a managed COM exception for a failed HRESULT.</summary>
    /// <param name="result">The HRESULT.</param>
    /// <exception cref="Win32Exception">The native endpoint operation failed.</exception>
    internal static void Check(int result)
    {
        if (result < 0)
        {
            throw new Win32Exception(result, "The Windows audio endpoint is unavailable.");
        }
    }

    /// <summary>Releases an optional owned COM interface.</summary>
    /// <param name="pointer">The interface.</param>
    internal static unsafe void Release(nint pointer)
    {
        if (pointer != 0)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, uint>)Table(pointer)[2])(pointer);
        }
    }

    /// <summary>Gets the current multimedia device.</summary>
    /// <param name="runtime">The COM runtime.</param>
    /// <param name="input">Use capture instead of playback.</param>
    /// <returns>An owned IMMDevice.</returns>
    private static unsafe nint DefaultDevice(IAudioComRuntime runtime, bool input)
    {
        var enumerator = nint.Zero;
        try
        {
            Check(runtime.CreateEnumerator(out enumerator));
            var device = nint.Zero;

            // mmdeviceapi.h: GetDefaultAudioEndpoint slot 4, eRender=0, eCapture=1, eMultimedia=1.
            var result = ((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Table(enumerator)[4])(enumerator, input ? 1 : 0, 1, &device);
            if (result < 0)
            {
                Release(device);
                Check(result);
            }

            return device;
        }
        finally
        {
            Release(enumerator);
        }
    }

    /// <summary>Reads and frees the task-allocated endpoint identity.</summary>
    /// <param name="device">The IMMDevice.</param>
    /// <param name="runtime">The allocation boundary.</param>
    /// <returns>The managed identity.</returns>
    private static unsafe string ReadId(nint device, IAudioComRuntime runtime)
    {
        var id = nint.Zero;
        try
        {
            // mmdeviceapi.h: IMMDevice::GetId is slot 5.
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(device)[5])(device, &id));
            return new((char*)id);
        }
        finally
        {
            runtime.Free(id);
        }
    }

    /// <summary>Gets a raw COM vtable.</summary>
    /// <param name="pointer">The COM interface.</param>
    /// <returns>The function pointers.</returns>
    private static unsafe nint* Table(nint pointer) => *(nint**)pointer;

    /// <summary>Rejects use after disposal and calls from a different apartment.</summary>
    private void VerifyAccess()
    {
        VerifyThread();
        ObjectDisposedException.ThrowIf(_volume.IsClosed, this);
    }

    /// <summary>Preserves COM apartment ownership.</summary>
    /// <exception cref="InvalidOperationException">The current thread does not own the apartment.</exception>
    private void VerifyThread()
    {
        if (Environment.CurrentManagedThreadId != _thread)
        {
            throw new InvalidOperationException("Audio endpoint calls must run on their owning COM worker.");
        }
    }
}
