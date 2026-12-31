// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Records the public service routing contract.</summary>
[System.Diagnostics.DebuggerDisplay("Fake desktop platform")]
internal sealed class FakeDesktopPlatform : IVirtualDesktopPlatform
{
    /// <summary>Gets or sets the platform result.</summary>
    internal bool Result { get; set; } = true;

    /// <summary>Gets whether disposal occurred.</summary>
    internal bool Disposed { get; private set; }

    /// <summary>Gets or sets a window known to be on another desktop.</summary>
    internal long HiddenWindow { get; set; }

    /// <summary>Gets the requested shortcuts.</summary>
    internal List<DesktopShortcut> Shortcuts { get; } = [];

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsCurrent(nint window) => Result && window != HiddenWindow;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsKnownCurrent(nint window) => IsCurrent(window);

    /// <inheritdoc />
    public bool SendShortcut(DesktopShortcut shortcut)
    {
        Shortcuts.Add(shortcut);
        return Result;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Follow(nint shellWindow, nint foreground) => Result;

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}
