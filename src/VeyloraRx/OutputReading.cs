// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>One observed output state or a reason to use Windows Sound settings.</summary>
/// <param name="Device">Opaque identity used only to bind a user request.</param>
/// <param name="Percent">Last measured master level.</param>
/// <param name="Muted">Last measured mute flag.</param>
/// <param name="Notice">Feedback from discovery or an interrupted command.</param>
internal readonly record struct OutputReading(string? Device, int Percent, bool Muted, string? Notice)
{
    /// <summary>Live playback action.</summary>
    internal const string Verb = "output-level";

    /// <summary>Mute toggle identifier.</summary>
    internal const string Toggle = "mute";

    /// <summary>Increase output level.</summary>
    internal const string Up = "volume-up";

    /// <summary>Decrease output level.</summary>
    internal const string Down = "volume-down";

    /// <summary>Creates a stable action from the last acknowledged device state.</summary>
    /// <param name="target">Audio action identifier.</param>
    /// <returns>One live row.</returns>
    internal Tile Row(string target)
    {
        var action = target switch
        {
            Up => "Volume up",
            Down => "Volume down",
            _ => Muted ? "Unmute output" : "Mute output",
        };
        if (Device is null)
        {
            var message = Notice is null ? "Checking output…" : $"{Notice}  ·  Open Sound settings";
            return new($"{action}    ·    {message}", Verb, target) { Metadata = Notice };
        }

        var status = $"{Percent}%{(Muted ? "  ·  Muted" : string.Empty)}";
        return new($"{action}    ·    {status}", Verb, target) { Metadata = Notice };
    }
}
