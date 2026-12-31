// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Simulates documented COM and keyboard operations.</summary>
[System.Diagnostics.DebuggerDisplay("Fake desktop calls")]
internal sealed class FakeDesktopApi : IDesktopNativeApi
{
    /// <summary>Defines a physically pressed key.</summary>
    private const short Pressed = short.MinValue;

    /// <summary>Gets or sets apartment initialization.</summary>
    internal int InitializeResult { get; set; }

    /// <summary>Gets or sets COM activation.</summary>
    internal int CreateResult { get; set; }

    /// <summary>Gets or sets the interface identity.</summary>
    internal long Manager { get; set; } = 1;

    /// <summary>Gets or sets the membership query outcome.</summary>
    internal int CurrentResult { get; set; }

    /// <summary>Gets or sets the membership value.</summary>
    internal int Current { get; set; }

    /// <summary>Gets or sets the desktop query outcome.</summary>
    internal int DesktopResult { get; set; }

    /// <summary>Gets or sets the known desktop.</summary>
    internal Guid Desktop { get; set; } = new("468227F3-05DE-461C-BA93-9957D79B9A21");

    /// <summary>Gets or sets movement acceptance.</summary>
    internal int MoveResult { get; set; }

    /// <summary>Gets or sets the shell process.</summary>
    internal uint ShellProcess { get; set; } = (uint)Environment.ProcessId;

    /// <summary>Gets or sets the foreground process.</summary>
    internal uint ForegroundProcess { get; set; } = uint.MaxValue;

    /// <summary>Gets or sets an input insertion override.</summary>
    internal int SendResult { get; set; } = -1;

    /// <summary>Gets or sets a physically held key.</summary>
    internal int HeldKey { get; set; }

    /// <summary>Gets the release count.</summary>
    internal int Releases { get; private set; }

    /// <summary>Gets the apartment teardown count.</summary>
    internal int Uninitializations { get; private set; }

    /// <summary>Gets accepted move attempts.</summary>
    internal int Moves { get; private set; }

    /// <summary>Gets the recorded input batches.</summary>
    internal List<DesktopKey[]> Inputs { get; } = [];

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int InitializeApartment() => InitializeResult;

    /// <inheritdoc />
    public int CreateManager(out nint manager)
    {
        manager = (nint)Manager;
        return CreateResult;
    }

    /// <inheritdoc />
    public int IsCurrent(nint manager, nint window, out int current)
    {
        current = Current;
        return CurrentResult;
    }

    /// <inheritdoc />
    public int GetDesktop(nint manager, nint window, out Guid desktop)
    {
        desktop = Desktop;
        return DesktopResult;
    }

    /// <inheritdoc />
    public int Move(nint manager, nint window, in Guid desktop)
    {
        Moves++;
        return MoveResult;
    }

    /// <inheritdoc />
    public void Release(nint manager) => Releases++;

    /// <inheritdoc />
    public void UninitializeApartment() => Uninitializations++;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public short KeyState(int key) => HeldKey == key ? Pressed : (short)0;

    /// <inheritdoc />
    public uint SendInputs(ReadOnlySpan<DesktopKey> keys)
    {
        Inputs.Add(keys.ToArray());
        return SendResult < 0 ? (uint)keys.Length : (uint)SendResult;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public uint GetProcessId(nint window) => window == 1 ? ShellProcess : ForegroundProcess;
}
