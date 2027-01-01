// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Operating-system operations required by the recovery transaction.</summary>
public interface IRecoveryPlatform
{
    /// <summary>Gets whether the guard process is still alive.</summary>
    bool IsGuardAlive { get; }

    /// <summary>Gets whether the current guard still permits work between full Explorer checks.</summary>
    bool HasGuardLease => IsGuardAlive;

    /// <summary>Checks Explorer without changing persistent settings.</summary>
    /// <returns>The operation result.</returns>
    bool EnsureExplorer();

    /// <summary>Starts and waits for an independent recovery guard.</summary>
    /// <param name="hostWindow">The hostWindow.</param>
    /// <param name="revealMessage">The revealMessage.</param>
    /// <returns>The operation result.</returns>
    bool ArmGuard(nint hostWindow, uint revealMessage);

    /// <summary>Allows guard startup to yield to an independent request to restore Windows.</summary>
    /// <param name="hostWindow">Owning desktop window.</param>
    /// <param name="revealMessage">Recovery notification message.</param>
    /// <param name="revealRequest">Caller-owned manual-reset request, if available.</param>
    /// <returns>Whether the guard completed its handshake.</returns>
    bool ArmGuard(nint hostWindow, uint revealMessage, WaitHandle? revealRequest) => ArmGuard(hostWindow, revealMessage);

    /// <summary>Hides only verified Explorer taskbars after recovery is ready.</summary>
    /// <returns>The operation result.</returns>
    bool TakeOver();

    /// <summary>Allows multi-surface platforms to stop between visibility changes.</summary>
    /// <param name="revealRequest">Caller-owned manual-reset request to restore Windows.</param>
    /// <returns>Whether all surfaces were taken over.</returns>
    bool TakeOver(WaitHandle? revealRequest) => TakeOver();

    /// <summary>Releases native surfaces and withdraws the host.</summary>
    /// <param name="hostWindow">The hostWindow.</param>
    void Reveal(nint hostWindow);
}
