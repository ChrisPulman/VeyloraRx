// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;

namespace VeyloraRx.Recovery;

/// <summary>A fail-safe, latched recovery session.</summary>
[System.Diagnostics.DebuggerDisplay("RecoverySession: {IsActive}")]
public sealed class RecoverySession : IDisposable
{
    /// <summary>Tracks platform for this recovery session.</summary>
    private readonly IRecoveryPlatform _platform;

    /// <summary>Tracks hostWindow for this recovery session.</summary>
    private nint _hostWindow;

    /// <summary>Tracks revealMessage for this recovery session.</summary>
    private uint _revealMessage;

    /// <summary>Tracks disposed for this recovery session.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="RecoverySession"/> class.</summary>
    /// <param name="platform">The platform.</param>
    public RecoverySession(IRecoveryPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        _platform = platform;
    }

    /// <summary>Gets whether VeyloraRx is active alongside Explorer.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Gets whether the current active guard permits the next operation in a layout batch.</summary>
    public bool HasGuardLease => IsActive && _platform.HasGuardLease;

    /// <summary>Arms independent recovery before allowing the host to activate.</summary>
    /// <param name="window">The window.</param>
    /// <param name="revealMessage">The revealMessage.</param>
    /// <returns>The operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Begin(nint window, uint revealMessage) => Begin(window, revealMessage, null);

    /// <summary>Checks for a concurrent reveal throughout the guard handshake and before hiding taskbars.</summary>
    /// <param name="window">Host window.</param>
    /// <param name="revealMessage">Host recovery notification.</param>
    /// <param name="revealRequest">Optional session event owned by the caller.</param>
    /// <returns>Whether the session took ownership.</returns>
    public bool Begin(nint window, uint revealMessage, WaitHandle? revealRequest)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (window == 0 || revealMessage < RecoveryConstants.FirstApplicationMessage || revealMessage > RecoveryConstants.LastApplicationMessage)
        {
            return false;
        }

        if (IsActive)
        {
            if (window != _hostWindow || revealMessage != _revealMessage)
            {
                return false;
            }

            if (revealRequest?.WaitOne(0) == true)
            {
                Reveal();
                return false;
            }

            return CheckHealth();
        }

        _hostWindow = window;
        _revealMessage = revealMessage;
        return Activate(revealRequest);
    }

    /// <summary>Latches native access until explicit resume.</summary>
    public void Reveal()
    {
        IsActive = false;
        _platform.Reveal(_hostWindow);
    }

    /// <summary>Releases ownership immediately when the independent guard exits.</summary>
    /// <returns>Whether the session remains active.</returns>
    public bool CheckHealth()
    {
        if (IsActive)
        {
            var healthy = false;
            try
            {
                healthy = _platform.IsGuardAlive;
            }
            finally
            {
                if (!healthy)
                {
                    Reveal();
                }
            }
        }

        return IsActive;
    }

    /// <summary>Rechecks recovery prerequisites before resuming.</summary>
    /// <returns>The operation result.</returns>
    public bool Resume()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return IsActive ? CheckHealth() : Activate(null);
    }

    /// <summary>Returns to native access; repeat calls are harmless.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Restore() => Reveal();

    /// <summary>Restores native access on shutdown.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Restore();
    }

    /// <summary>Returns to native access on every unsuccessful activation.</summary>
    /// <param name="revealRequest">Optional external request observed before, during and after guard startup.</param>
    /// <returns>Whether takeover succeeded.</returns>
    private bool Activate(WaitHandle? revealRequest)
    {
        try
        {
            IsActive = _hostWindow != 0
                && _platform.EnsureExplorer()
                && revealRequest?.WaitOne(0) != true
                && _platform.ArmGuard(_hostWindow, _revealMessage, revealRequest)
                && revealRequest?.WaitOne(0) != true
                && _platform.TakeOver(revealRequest)
                && RetainsOwnership(revealRequest);
        }
        finally
        {
            if (!IsActive)
            {
                _platform.Reveal(_hostWindow);
            }
        }

        return IsActive;
    }

    /// <summary>Closes the final takeover boundary before latching active ownership.</summary>
    /// <param name="revealRequest">Independent request to return to Windows.</param>
    /// <returns>Whether the guard still permits ownership and no reveal is pending.</returns>
    private bool RetainsOwnership(WaitHandle? revealRequest) =>
        revealRequest?.WaitOne(0) != true && _platform.HasGuardLease;
}
