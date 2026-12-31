// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Models lifetimes and visibility without calling Windows.</summary>
[System.Diagnostics.DebuggerDisplay("{Calls}")]
internal sealed class FakeJournalPlatform : IRecoveryJournalPlatform
{
    /// <summary>Gets or sets the current simulated session.</summary>
    public int SessionId
    {
        get => SessionFailure ? throw new System.ComponentModel.Win32Exception() : field;
        set;
    }

    /// <summary>Gets or sets whether session lookup fails during replay.</summary>
    public bool SessionFailure { get; set; }

    /// <summary>Gets or sets whether the recorded host survives.</summary>
    public bool OwnerAlive { get; set; }

    /// <summary>Gets or sets whether the recorded Explorer survives.</summary>
    public bool ExplorerAlive { get; set; }

    /// <summary>Gets or sets whether the exact window identity matches.</summary>
    public bool Match { get; set; } = true;

    /// <summary>Gets or sets a handle now owned by a replacement surface.</summary>
    public long ReplacedHandle { get; set; } = -1;

    /// <summary>Gets the number of lifetime checks.</summary>
    public int IdentityChecks { get; private set; }

    /// <summary>Gets or sets the operation postcondition.</summary>
    public bool Success { get; set; } = true;

    /// <summary>Gets the observed mutation order.</summary>
    public string Calls { get; private set; } = string.Empty;

    /// <summary>Gets or sets a callback for a request racing the final identity check.</summary>
    public Action? OnMatch { get; set; }

    /// <summary>Gets or sets an isolated mutation callback for crash-ordering tests.</summary>
    public Action<bool>? OnSet { get; set; }

    /// <inheritdoc/>
    public bool IsAlive(RecoveryOwner owner) => owner.ProcessId == 1 ? OwnerAlive : ExplorerAlive;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Matches(RecoveryWindowIdentity window)
    {
        OnMatch?.Invoke();
        IdentityChecks++;
        return Match && window.Handle != ReplacedHandle;
    }

    /// <inheritdoc/>
    public bool SetVisible(RecoveryWindowIdentity window, bool visible)
    {
        OnSet?.Invoke(visible);
        Calls += visible ? "R" : "H";
        return Success;
    }
}
