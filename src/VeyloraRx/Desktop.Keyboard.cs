// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Pairs consumed local keys and leaves system shortcuts with Windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>The standard key release notification.</summary>
    private const uint KeyUp = 0x101;

    /// <summary>Tracks only virtual keys consumed by this desktop's controls.</summary>
    private UInt128 _consumed;

    /// <summary>Routes panel input before dialog translation and pairs handled presses with their releases.</summary>
    /// <param name="message">The current native message.</param>
    /// <param name="passThrough">Whether to bypass dialog translation for a protected combination.</param>
    /// <returns>True for a message consumed by VeyloraRx.</returns>
    internal bool RouteKey(in NativeMessage message, out bool passThrough)
    {
        passThrough = false;
        if (_explorers.Count > 0 && (_explorers.TryGetValue(message.Window, out var explorer) || _explorers.TryGetValue(NativeMethods.GetParent(message.Window), out explorer)))
        {
            return explorer.Key(message);
        }

        return message.Message == MouseWheel ? ScrollResults(in message) : RouteKeyboard(in message, out passThrough);
    }

    /// <summary>Pairs key presses and releases while preserving protected shortcuts.</summary>
    /// <param name="message">The native keyboard message.</param>
    /// <param name="passThrough">Whether Windows owns this combination.</param>
    /// <returns>True for a consumed keyboard event.</returns>
    private bool RouteKeyboard(in NativeMessage message, out bool passThrough)
    {
        passThrough = false;
        if (message.Message is not (KeyDown or KeyUp) || message.Word > 0x7F)
        {
            return false;
        }

        var key = (int)message.Word;
        var bit = (UInt128)1 << key;
        var consumed = (_consumed & bit) != 0;
        _consumed &= ~bit;
        if (message.Message == KeyUp)
        {
            return consumed;
        }

        if (!State.IsOpen || (message.Window != Edit && message.Window != ListWindow))
        {
            return false;
        }

        passThrough = ProtectedChord(key);
        if (passThrough || !HandleKey(in message))
        {
            return false;
        }

        _consumed |= bit;
        return true;
    }

    /// <summary>Preserves shell modifiers, text selection, and system editing combinations.</summary>
    /// <param name="key">Current virtual key.</param>
    /// <returns>True for an unassigned modifier combination.</returns>
    private bool ProtectedChord(int key)
    {
        const int Shift = 0x10;
        const int Alt = 0x12;
        const int LeftWindows = 0x5B;
        const int RightWindows = 0x5C;
        return KeyState(LeftWindows) < 0 || KeyState(RightWindows) < 0 || KeyState(Alt) < 0 || KeyState(Shift) < 0
            || (KeyState(ControlKey) < 0 && key is EnterKey or EscapeKey or DeleteKey);
    }
}
