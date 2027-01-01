// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace VeyloraRx.Controls;

/// <summary>Blittable, reflection-free Windows COM activation.</summary>
internal sealed class AudioComRuntime : IAudioComRuntime
{
    /// <summary>Gets the stateless native boundary.</summary>
    internal static AudioComRuntime Instance { get; } = new();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Initialize() => NativeMethods.CoInitializeEx(0, 0);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Uninitialize() => NativeMethods.CoUninitialize();

    /// <inheritdoc/>
    public unsafe int CreateEnumerator(out nint enumerator)
    {
        var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        var iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        var pointer = nint.Zero;
        var result = NativeMethods.CoCreateInstance(&clsid, 0, 1, &iid, &pointer);
        enumerator = pointer;
        return result;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Free(nint pointer) => NativeMethods.CoTaskMemFree(pointer);
}
