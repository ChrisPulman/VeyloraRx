// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls;

/// <summary>One default playback device owned by a single COM worker.</summary>
public interface IAudioEndpoint : IDisposable
{
    /// <summary>Gets the Windows endpoint identifier.</summary>
    string Id { get; }

    /// <summary>Reads the current master volume and mute state.</summary>
    /// <returns>Observed percentage and mute flag.</returns>
    (int Percent, bool Muted) Read();

    /// <summary>Applies a user command to this endpoint only.</summary>
    /// <param name="change">Explicit adjustment.</param>
    void Apply(AudioChange change);

    /// <summary>Subscribes to volume and mute changes.</summary>
    /// <param name="callback">Borrowed IAudioEndpointVolumeCallback.</param>
    void Subscribe(nint callback);

    /// <summary>Removes a registered callback before releasing the device.</summary>
    /// <param name="callback">Original IAudioEndpointVolumeCallback.</param>
    void Unsubscribe(nint callback);
}
