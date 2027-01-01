// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;

namespace VeyloraRx.Controls;

/// <summary>Hands allowlisted commands directly to the Windows shell or keyboard API.</summary>
[System.Diagnostics.DebuggerDisplay("Windows control launcher")]
public sealed class WindowsControlLauncher : IControlLauncher
{
    /// <summary>The key release flag.</summary>
    private const uint KeyUp = 2;

    /// <summary>The flag for keys prefixed with an extended scan code.</summary>
    private const uint ExtendedKey = 1;

    /// <summary>The shell error result ceiling.</summary>
    private const int ShellErrorMaximum = 32;

    /// <summary>Canonical Control Panel targets in the fixed catalogue.</summary>
    private const string PanelPrefix = "panel:";

    /// <summary>Windows host for named Control Panel pages.</summary>
    private static readonly string PanelHost = Path.Combine(Environment.SystemDirectory, "control.exe");

    /// <summary>Fixed local tools and their optional MMC console arguments.</summary>
    private static readonly Dictionary<string, (string Executable, string? Console)> NativeTools = new(StringComparer.Ordinal)
    {
        ["native:devmgmt.msc"] = ("mmc.exe", "devmgmt.msc"),
        ["native:services.msc"] = ("mmc.exe", "services.msc"),
        ["native:eventvwr.msc"] = ("mmc.exe", "eventvwr.msc"),
        ["native:diskmgmt.msc"] = ("mmc.exe", "diskmgmt.msc"),
        ["native:compmgmt.msc"] = ("mmc.exe", "compmgmt.msc"),
        ["native:certmgr.msc"] = ("mmc.exe", "certmgr.msc"),
        ["native:certlm.msc"] = ("mmc.exe", "certlm.msc"),
        ["native:taskschd.msc"] = ("mmc.exe", "taskschd.msc"),
        ["native:msinfo32.exe"] = ("msinfo32.exe", null),
        ["native:resmon.exe"] = ("resmon.exe", null),
        ["native:dxdiag.exe"] = ("dxdiag.exe", null),
    };

    /// <summary>Pairs each approved native key sequence with its displayed shortcut. Dedicated media keys have no chord.</summary>
    private static readonly Dictionary<string, (string? Label, byte[] Keys)> KeySequences = new(StringComparer.Ordinal)
    {
        ["key:start"] = ("Win", [0x5B]),
        ["key:run"] = ("Win + R", [0x5B, 0x52]),
        ["key:search"] = ("Win + S", [0x5B, 0x53]),
        ["key:quick-settings"] = ("Win + A", [0x5B, 0x41]),
        ["key:notifications"] = ("Win + N", [0x5B, 0x4E]),
        ["key:tray"] = ("Win + B", [0x5B, 0x42]),
        ["key:task-view"] = ("Win + Tab", [0x5B, 0x09]),
        ["key:show-desktop"] = ("Win + D", [0x5B, 0x44]),
        ["key:minimize-all"] = ("Win + M", [0x5B, 0x4D]),
        ["key:restore-minimized"] = ("Win + Shift + M", [0x5B, 0x10, 0x4D]),
        ["key:file-explorer"] = ("Win + E", [0x5B, 0x45]),
        ["key:task-manager"] = ("Ctrl + Shift + Esc", [0x11, 0x10, 0x1B]),
        ["key:clipboard"] = ("Win + V", [0x5B, 0x56]),
        ["key:cast"] = ("Win + K", [0x5B, 0x4B]),
        ["key:projection"] = ("Win + P", [0x5B, 0x50]),
        ["key:emoji"] = ("Win + .", [0x5B, 0xBE]),
        ["key:dictation"] = ("Win + H", [0x5B, 0x48]),
        ["key:widgets"] = ("Win + W", [0x5B, 0x57]),
        ["key:gamebar"] = ("Win + G", [0x5B, 0x47]),
        ["key:snap"] = ("Win + Z", [0x5B, 0x5A]),
        ["key:accessibility"] = ("Win + U", [0x5B, 0x55]),

        // Numeric keypad plus/minus avoid layout-dependent OEM punctuation keys.
        ["key:magnifier-zoom-in"] = ("Win + Plus", [0x5B, 0x6B]),
        ["key:magnifier-zoom-out"] = ("Win + Minus", [0x5B, 0x6D]),
        ["key:magnifier-close"] = ("Win + Esc", [0x5B, 0x1B]),
        ["key:narrator-toggle"] = ("Win + Ctrl + Enter", [0x5B, 0x11, 0x0D]),
        ["key:on-screen-keyboard"] = ("Win + Ctrl + O", [0x5B, 0x11, 0x4F]),
        ["key:live-captions"] = ("Win + Ctrl + L", [0x5B, 0x11, 0x4C]),
        ["key:color-filters-toggle"] = ("Win + Ctrl + C", [0x5B, 0x11, 0x43]),

        // Windows specifies the left Alt and Shift keys for these two gestures.
        ["key:high-contrast-toggle"] = ("Left Alt + Left Shift + Print Screen", [0xA4, 0xA0, 0x2C]),
        ["key:mouse-keys-toggle"] = ("Left Alt + Left Shift + Num Lock", [0xA4, 0xA0, 0x90]),
        ["key:voice-typing-focus"] = ("Win + Alt + H", [0x5B, 0x12, 0x48]),
        ["key:input-language-next"] = ("Win + Space", [0x5B, 0x20]),
        ["key:input-language-previous"] = ("Win + Shift + Space", [0x5B, 0x10, 0x20]),
        ["key:input-option-previous"] = ("Win + Ctrl + Space", [0x5B, 0x11, 0x20]),
        ["key:taskbar-focus"] = ("Win + T", [0x5B, 0x54]),
        ["key:sound-output"] = ("Win + Ctrl + V", [0x5B, 0x11, 0x56]),
        ["key:clock-flyout"] = ("Win + Alt + D", [0x5B, 0x12, 0x44]),
        ["key:quick-assist"] = ("Win + Ctrl + Q", [0x5B, 0x11, 0x51]),
        ["key:win-x"] = ("Win + X", [0x5B, 0x58]),
        ["key:volume-up"] = (null, [0xAF]),
        ["key:volume-down"] = (null, [0xAE]),
        ["key:mute"] = (null, [0xAD]),
        ["key:play"] = (null, [0xB3]),
        ["key:next"] = (null, [0xB0]),
        ["key:previous"] = (null, [0xB1]),
    };

    /// <summary>Registered once after the fixed shortcuts and reused across all launcher instances.</summary>
    private static readonly SystemControl[] Pinned = CreateTaskbarControls();

    /// <summary>The shell launch implementation.</summary>
    private readonly Func<nint, nint, nint, nint, nint, int, nint> _open;

    /// <summary>The keyboard implementation.</summary>
    private readonly Action<byte, byte, uint, nuint> _key;

    /// <summary>The keyboard state query.</summary>
    private readonly Func<int, short> _keyState;

    /// <summary>Initializes a new instance of the <see cref="WindowsControlLauncher"/> class.</summary>
    public WindowsControlLauncher()
        : this(NativeMethods.ShellExecute, NativeMethods.KeyboardEvent, NativeMethods.GetAsyncKeyState)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsControlLauncher"/> class.</summary>
    /// <param name="open">Optional shell API implementation for host integration and testing.</param>
    /// <param name="key">Optional keyboard API implementation for host integration and testing.</param>
    public WindowsControlLauncher(
        Func<nint, nint, nint, nint, nint, int, nint> open,
        Action<byte, byte, uint, nuint> key)
        : this(open, key, static _ => 0)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsControlLauncher"/> class.</summary>
    /// <param name="open">The shell API implementation.</param>
    /// <param name="key">The keyboard API implementation.</param>
    /// <param name="keyState">The physical key state query.</param>
    public WindowsControlLauncher(
        Func<nint, nint, nint, nint, nint, int, nint> open,
        Action<byte, byte, uint, nuint> key,
        Func<int, short> keyState)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(keyState);
        _open = open;
        _key = key;
        _keyState = keyState;
    }

    /// <summary>Gets the ten numbered taskbar positions for each approved gesture.</summary>
    internal static ReadOnlySpan<SystemControl> TaskbarControls => Pinned;

    /// <inheritdoc/>
    public unsafe void Execute(SystemControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!SystemControls.IsRegistered(control))
        {
            throw new ArgumentException("Only registered controls can be launched.", nameof(control));
        }

        if (KeySequences.TryGetValue(control.Target, out var binding))
        {
            ReadOnlySpan<int> modifiers = [0x10, 0x11, 0x12, 0x5B, 0x5C, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5];
            foreach (var modifier in modifiers)
            {
                if (_keyState(modifier) < 0)
                {
                    throw new InvalidOperationException("Release modifier keys before opening a Windows control.");
                }
            }

            SendSequence(binding.Keys, 0);
            return;
        }

        var destination = control.Target;
        string? arguments = null;
        if (destination.StartsWith(PanelPrefix, StringComparison.Ordinal))
        {
            arguments = string.Concat("/name ", destination.AsSpan(PanelPrefix.Length));
            destination = PanelHost;
        }
        else if (NativeTools.TryGetValue(control.Target, out var tool))
        {
            destination = Path.Combine(Environment.SystemDirectory, tool.Executable);
            if (tool.Console is not null)
            {
                arguments = $"\"{Path.Combine(Environment.SystemDirectory, tool.Console)}\"";
            }
        }

        nint result;
        fixed (char* operation = "open")
        {
            fixed (char* target = &System.Runtime.InteropServices.MemoryMarshal.GetReference(destination.AsSpan()))
            {
                fixed (char* parameters = arguments)
                {
                    result = _open(0, (nint)operation, (nint)target, (nint)parameters, 0, 1);
                }
            }
        }

        if (result <= ShellErrorMaximum)
        {
            throw new Win32Exception((int)result, "Windows could not open the requested control.");
        }
    }

    /// <summary>Looks up the label paired with the exact keys used for dispatch.</summary>
    /// <param name="target">The registered keyboard destination.</param>
    /// <returns>The shortcut or null for destinations without a chord.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Shortcut(string target) => KeySequences.GetValueOrDefault(target).Label;

    /// <summary>Identifies shell chords without diverting volume or media keys from the foreground application.</summary>
    /// <param name="target">An allowlisted destination.</param>
    /// <returns>Whether the shortcut begins with the Windows key.</returns>
    internal static bool UsesWindowsKey(string target) => KeySequences.TryGetValue(target, out var binding) && binding.Keys[0] == 0x5B;

    /// <summary>Builds the allowlist and its keyboard sequences from the same position and gesture.</summary>
    /// <returns>Controls in search order. Position ten uses the zero key.</returns>
    private static SystemControl[] CreateTaskbarControls()
    {
        const int Positions = 10;
        const int Actions = 5;
        const byte Win = 0x5B;
        const byte Alt = 0x12;
        const byte Ctrl = 0x11;
        const byte Shift = 0x10;
        var controls = new SystemControl[Positions * Actions];
        var index = 0;
        void Add(string prefix, string title, string chord, ReadOnlySpan<byte> modifiers)
        {
            for (var position = 1; position <= Positions; position++)
            {
                var digit = (byte)('0' + (position % Positions));
                var id = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}-{position}");
                var target = $"key:{id}";
                var label = $"{chord} + {(char)digit}";
                KeySequences.Add(target, (label, [Win, .. modifiers, digit]));
                controls[index] = new(id, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{title} {position}"), target);
                index++;
            }
        }

        Add("jump-list", "Jump list for pinned taskbar app", "Win + Alt", [Alt]);
        Add("taskbar-open", "Open or switch to pinned taskbar app", "Win", []);
        Add("taskbar-new", "New instance of pinned taskbar app", "Win + Shift", [Shift]);
        Add("taskbar-last", "Last active window of pinned taskbar app", "Win + Ctrl", [Ctrl]);
        Add("taskbar-admin", "Run as administrator · Pinned taskbar app", "Win + Ctrl + Shift", [Ctrl, Shift]);
        return controls;
    }

    /// <summary>Sends each key with an unconditional release, including partial failures.</summary>
    /// <param name="keys">The approved sequence.</param>
    /// <param name="index">The next key.</param>
    private void SendSequence(byte[] keys, int index)
    {
        if (index == keys.Length)
        {
            return;
        }

        var key = keys[index];
        var flags = key is 0x5B or 0x2C or 0x90 ? ExtendedKey : 0;
        byte scan = key switch
        {
            0x5B => 0x5B,
            0x2C => 0x37,
            0x90 => 0x45,
            0xA0 => 0x2A,
            0xA4 => 0x38,
            _ => 0,
        };
        try
        {
            _key(key, scan, flags, 0);
            SendSequence(keys, index + 1);
        }
        finally
        {
            _key(key, scan, flags | KeyUp, 0);
        }
    }
}
