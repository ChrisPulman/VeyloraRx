// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Supplies deterministic acquisition results.</summary>
[System.Diagnostics.DebuggerDisplay("Fake icon API")]
internal sealed class FakeIconApi : IApplicationIconApi
{
    /// <summary>Gets or sets current ownership.</summary>
    internal bool Current { get; set; } = true;

    /// <summary>Gets or sets remaining identity successes.</summary>
    internal int RemainingChecks { get; set; } = int.MaxValue;

    /// <summary>Gets or sets window icon.</summary>
    internal nint Borrowed { get; set; } = 1;

    /// <summary>Gets or sets class icon.</summary>
    internal nint Class { get; set; }

    /// <summary>Gets or sets copied icon.</summary>
    internal nint Copied { get; set; } = 2;

    /// <summary>Gets or sets file icon.</summary>
    internal nint File { get; set; }

    /// <summary>Gets release count.</summary>
    internal int Releases { get; private set; }

    /// <inheritdoc />
    public bool IsCurrent(WindowItem window)
    {
        var remaining = RemainingChecks;
        RemainingChecks--;
        return Current && remaining > 0;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint WindowIcon(nint window, int kind) => Borrowed;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint ClassIcon(nint window, int index) => Class;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint Copy(nint icon, int pixels) => Copied;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint FileIcon(string path, int pixels) => File;

    /// <inheritdoc />
    public bool Release(nint icon)
    {
        Releases++;
        return true;
    }
}
