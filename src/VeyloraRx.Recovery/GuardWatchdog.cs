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

    /// <summary>Separates inexpensive process waits from bounded responsiveness probes.</summary>
    private const int ProbeInterval = 10;

    /// <summary>Counts process-watch turns since the last probe.</summary>
    private int _ticks;

    /// <summary>Counts consecutive responsiveness failures.</summary>
    private int _failures;

    /// <summary>Gets whether the next turn must perform a bounded responsiveness probe.</summary>
    public bool ProbeDue => _ticks + 1 == ProbeInterval;

    /// <summary>Advances one independent guard turn and returns a recovery decision.</summary>
    /// <param name="responsive">The probe result when a probe was due.</param>
    /// <param name="emergencyRequested">Whether the guard received its emergency hotkey.</param>
    /// <returns>Whether native access must be restored now.</returns>
    public bool Observe(bool responsive, bool emergencyRequested)
    {
        _ticks++;
        if (_ticks == ProbeInterval)
        {
            _ticks = 0;
            _failures = responsive ? 0 : _failures + 1;
        }

        return _failures >= FailureLimit || emergencyRequested;
    }
}
