// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>One observed audio state or a reason to use Windows Sound settings.</summary>
/// <param name="Device">Opaque identity used only to bind a user request.</param>
/// <param name="Percent">Last measured master level.</param>
/// <param name="Muted">Last measured mute flag.</param>
/// <param name="Notice">Feedback from discovery or an interrupted command.</param>
internal readonly record struct OutputReading(string? Device, int Percent, bool Muted, string? Notice)
{
    /// <summary>Live playback action.</summary>
    internal const string Verb = "output-level";

    /// <summary>Switch the single active audio subscription.</summary>
    internal const string Switch = "audio-device";

    /// <summary>Mute toggle identifier.</summary>
    internal const string Toggle = "mute";

    /// <summary>Increase output level.</summary>
    internal const string Up = "volume-up";

    /// <summary>Decrease output level.</summary>
    internal const string Down = "volume-down";

    /// <summary>Creates a stable action from the last acknowledged device state.</summary>
    /// <param name="target">Audio action identifier.</param>
    /// <param name="input">Whether capture is selected.</param>
    /// <returns>One live row.</returns>
    internal Tile Row(string target, bool input)
    {
        if (target == Switch)
        {
            const string Hint = "Switch between the default microphone and playback device without changing either level.";
            return new(input ? "Output controls" : "Microphone controls", Verb, target) { Metadata = Hint };
        }

        var action = ActionName(target, input);
        if (Device is null)
        {
            var pending = input ? "Checking input…" : "Checking output…";
            var message = Notice is null ? pending : $"{Notice}  ·  Open Sound settings";
            return new($"{action}    ·    {message}", Verb, target) { Metadata = Notice ?? pending };
        }

        var status = $"{Percent}%{(Muted ? "  ·  Muted" : string.Empty)}";
        var hint = input ? "Adjust the default microphone. This affects other applications." : null;
        return new($"{action}    ·    {status}", Verb, target) { Metadata = Notice ?? hint };
    }

    /// <summary>Names the target explicitly before a device change.</summary>
    /// <param name="target">Selected control.</param>
    /// <param name="input">Whether capture is selected.</param>
    /// <returns>Action label.</returns>
    private string ActionName(string target, bool input) => target switch
    {
        Up => input ? "Microphone volume up" : "Volume up",
        Down => input ? "Microphone volume down" : "Volume down",
        _ when input => Muted ? "Unmute microphone" : "Mute microphone",
        _ => Muted ? "Unmute output" : "Mute output",
    };
}
