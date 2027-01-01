// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Records recovery calls without interacting with the desktop.</summary>
[System.Diagnostics.DebuggerDisplay("{Calls}")]
internal sealed class FakeRecoveryPlatform : IRecoveryPlatform
{
    /// <summary>Gets or sets whether Explorer is available.</summary>
    public bool Explorer { get; set; } = true;

    /// <summary>Gets or sets whether the independent guard is available.</summary>
    public bool Guard { get; set; } = true;

    /// <summary>Gets or sets whether takeover succeeds.</summary>
    public bool Takeover { get; set; } = true;

    /// <summary>Gets the calls in transaction order.</summary>
    public string Calls { get; private set; } = string.Empty;

    /// <summary>Gets or sets a fault at an initialization boundary.</summary>
    public char Fault { get; set; }

    /// <summary>Gets or sets an event delivered during the final visibility mutation.</summary>
    public Action? DuringTakeover { get; set; }

    /// <inheritdoc/>
    public bool IsGuardAlive
    {
        get
        {
            Fail('H');
            return Guard;
        }
    }

    /// <inheritdoc/>
    public bool EnsureExplorer()
    {
        Calls += "E";
        Fail('E');
        return Explorer;
    }

    /// <inheritdoc/>
    public bool ArmGuard(nint hostWindow, uint revealMessage)
    {
        Calls += "G";
        Fail('G');
        return Guard;
    }

    /// <inheritdoc/>
    public bool TakeOver()
    {
        Calls += "T";
        Fail('T');
        DuringTakeover?.Invoke();
        return Takeover;
    }

    /// <inheritdoc/>
    public void Reveal(nint hostWindow) => Calls += "R";

    /// <summary>Models a journal, process or native initialization exception.</summary>
    /// <param name="boundary">The boundary being entered.</param>
    /// <exception cref="IOException">The selected initialization boundary failed.</exception>
    private void Fail(char boundary)
    {
        if (Fault == boundary)
        {
            throw new IOException("Injected initialization failure.");
        }
    }
}
