// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Records native commands without issuing system actions.</summary>
[System.Diagnostics.DebuggerDisplay("Fake window adapter")]
internal sealed class FakeWindowSystem : IWindowSystem
{
    /// <summary>Defines the fake process identity.</summary>
    private const uint ProcessId = 2;

    /// <summary>Gets or sets the foreground task.</summary>
    public long Foreground { get; set; }

    /// <summary>Gets or sets the command outcome.</summary>
    public bool Result { get; set; } = true;

    /// <summary>Gets or sets the task snapshot.</summary>
    public IReadOnlyList<WindowItem> Items { get; set; } = [new(1, ProcessId, "Editor", "editor", "editor.exe", false, false) { ProcessStartTime = 1, ThreadId = 1 }];

    /// <summary>Gets the activation count.</summary>
    public int Activations { get; private set; }

    /// <summary>Gets the minimize count.</summary>
    public int Minimizations { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<WindowItem> ReadWindows(nint excludedWindow) => excludedWindow == 0 ? Items : [];

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public uint GetProcessId(nint window) => ProcessId;

    /// <inheritdoc />
    public bool Activate(nint window)
    {
        Activations++;
        return Result;
    }

    /// <inheritdoc />
    public bool Minimize(nint window)
    {
        Minimizations++;
        return Result;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Close(nint window) => Result;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Snap(nint window, SnapPosition position) => Result;
}
