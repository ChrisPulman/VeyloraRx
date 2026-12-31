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

    /// <summary>The shell error result ceiling.</summary>
    private const int ShellErrorMaximum = 32;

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

    /// <summary>The approved native key sequences.</summary>
    private static readonly Dictionary<string, byte[]> KeySequences = new(StringComparer.Ordinal)
    {
        ["key:start"] = [0x5B],
        ["key:run"] = [0x5B, 0x52],
        ["key:search"] = [0x5B, 0x53],
        ["key:quick-settings"] = [0x5B, 0x41],
        ["key:notifications"] = [0x5B, 0x4E],
        ["key:tray"] = [0x5B, 0x42],
        ["key:task-view"] = [0x5B, 0x09],
        ["key:task-manager"] = [0x11, 0x10, 0x1B],
        ["key:clipboard"] = [0x5B, 0x56],
        ["key:cast"] = [0x5B, 0x4B],
        ["key:projection"] = [0x5B, 0x50],
        ["key:emoji"] = [0x5B, 0xBE],
        ["key:dictation"] = [0x5B, 0x48],
        ["key:widgets"] = [0x5B, 0x57],
        ["key:gamebar"] = [0x5B, 0x47],
        ["key:snap"] = [0x5B, 0x5A],
        ["key:accessibility"] = [0x5B, 0x55],
        ["key:win-x"] = [0x5B, 0x58],
        ["key:volume-up"] = [0xAF],
        ["key:volume-down"] = [0xAE],
        ["key:mute"] = [0xAD],
        ["key:play"] = [0xB3],
        ["key:next"] = [0xB0],
        ["key:previous"] = [0xB1],
    };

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

    /// <inheritdoc/>
    public unsafe void Execute(SystemControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        var registered = false;
        foreach (var item in SystemControls.Items)
        {
            if (item != control)
            {
                continue;
            }

            registered = true;
            break;
        }

        if (!registered)
        {
            throw new ArgumentException("Only registered controls can be launched.", nameof(control));
        }

        if (KeySequences.TryGetValue(control.Target, out var keys))
        {
            ReadOnlySpan<int> modifiers = [0x10, 0x11, 0x12, 0x5B, 0x5C];
            foreach (var modifier in modifiers)
            {
                if (_keyState(modifier) < 0)
                {
                    throw new InvalidOperationException("Release modifier keys before opening a Windows control.");
                }
            }

            SendSequence(keys, 0);
            return;
        }

        var destination = control.Target;
        string? arguments = null;
        if (NativeTools.TryGetValue(control.Target, out var tool))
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

    /// <summary>Identifies shell chords without diverting volume or media keys from the foreground application.</summary>
    /// <param name="target">An allowlisted destination.</param>
    /// <returns>Whether the shortcut begins with the Windows key.</returns>
    internal static bool UsesWindowsKey(string target) => KeySequences.TryGetValue(target, out var keys) && keys[0] == 0x5B;

    /// <summary>Sends each key with an unconditional release, including partial failures.</summary>
    /// <param name="keys">The approved sequence.</param>
    /// <param name="index">The next key.</param>
    private void SendSequence(byte[] keys, int index)
    {
        if (index == keys.Length)
        {
            return;
        }

        try
        {
            _key(keys[index], 0, 0, 0);
            SendSequence(keys, index + 1);
        }
        finally
        {
            _key(keys[index], 0, KeyUp, 0);
        }
    }
}
