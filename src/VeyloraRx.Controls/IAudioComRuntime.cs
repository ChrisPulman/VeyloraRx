// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls;

/// <summary>Separates COM activation and allocation from endpoint vtable calls.</summary>
internal interface IAudioComRuntime
{
    /// <summary>Initializes MTA on the caller.</summary>
    /// <returns>The HRESULT.</returns>
    int Initialize();

    /// <summary>Balances initialization on the same caller.</summary>
    void Uninitialize();

    /// <summary>Creates the device enumerator.</summary>
    /// <param name="enumerator">The owned interface.</param>
    /// <returns>The HRESULT.</returns>
    int CreateEnumerator(out nint enumerator);

    /// <summary>Frees task memory.</summary>
    /// <param name="pointer">The optional allocation.</param>
    void Free(nint pointer);
}
