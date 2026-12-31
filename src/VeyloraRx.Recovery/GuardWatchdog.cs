// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Deterministic sustained-stall policy, independent of UI dispatch and wall-clock test delays.</summary>
[System.Diagnostics.DebuggerDisplay("Failures: {_failures}")]
public sealed class GuardWatchdog
{
    /// <summary>Bounds consecutive failed probes before yielding native control.</summary>
    private const int FailureLimit = 3;

    /// <summary>Counts consecutive responsiveness failures.</summary>
    private int _failures;

    /// <summary>Accounts for one actual probe or an immediate emergency request.</summary>
    /// <param name="responsive">Whether the host responded within the deadline.</param>
    /// <param name="emergencyRequested">Whether the guard received its emergency hotkey.</param>
    /// <returns>Whether native access must be restored now.</returns>
    public bool Observe(bool responsive, bool emergencyRequested)
    {
        _failures = responsive ? 0 : _failures + 1;
        return _failures >= FailureLimit || emergencyRequested;
    }
}
