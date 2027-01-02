// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Runs bounded native panel entrances on the desktop message thread.</summary>
internal sealed partial class Desktop
{
    /// <summary>Private entrance timer.</summary>
    private const nuint MotionTimer = 2;

    /// <summary>Client animation preference.</summary>
    private const uint ClientAreaAnimation = 0x1042;

    /// <summary>Windows high contrast query.</summary>
    private const uint GetHighContrast = 0x0042;

    /// <summary>Move without resizing, activation or stacking changes.</summary>
    private const uint MoveOnly = 0x0015;

    /// <summary>Two DWORDs and space for the borrowed scheme pointer on 64-bit Windows.</summary>
    private const int ContrastSize = 16;

    /// <summary>Current trajectory.</summary>
    private PanelMotion _panelMotion;

    /// <summary>Resting bounds.</summary>
    private NativeRect _motionTarget;

    /// <summary>Monotonic start time.</summary>
    private long _motionStarted;

    /// <summary>Whether a timer owns the panel position.</summary>
    private bool _motionActive;

    /// <summary>Gets the native animation timer registration operation.</summary>
    internal Func<nint, bool> StartMotionTimer { get; init; } = static bar => SetTimer(bar, MotionTimer, 0x10, 0) != 0;

    /// <summary>Checks the captured system preferences before starting a transition.</summary>
    /// <param name="theme">Explicit theme.</param>
    /// <param name="enabled">Client animation setting.</param>
    /// <param name="read">Contrast query status.</param>
    /// <param name="flags">High contrast flags.</param>
    /// <returns>Whether motion is permitted.</returns>
    internal static bool AllowsMotion(string theme, uint enabled, int read, uint flags) =>
        theme != "HighContrast" && enabled != 0 && read != 0 && (flags & 1) == 0;

    /// <summary>Shows the panel using the captured transition preference.</summary>
    /// <param name="animate">Whether to start the entrance animation.</param>
    internal void ShowPanel(bool animate)
    {
        StopPanelMotion();
        if (animate)
        {
            StartPanelMotion(Environment.TickCount64);
        }

        _ = ShowWindow(Panel, ShowNormal);
        RedrawSurface(Panel);
    }

    /// <summary>Starts a transition using the last successfully positioned panel.</summary>
    /// <param name="now">Monotonic start time.</param>
    internal void StartPanelMotion(long now)
    {
        if (GetWindowRect(Panel, out _motionTarget) == 0)
        {
            return;
        }

        _panelMotion = PanelMotion.For(_palette.Family);
        _motionStarted = now;
        _motionActive = true;
        MovePanel(0);
        if (!StartMotionTimer(Bar))
        {
            StopPanelMotion();
        }
    }

    /// <summary>Reads the native HIGHCONTRAST structure.</summary>
    /// <param name="action">System preference.</param>
    /// <param name="parameter">Size of the structure.</param>
    /// <param name="contrast">Output structure.</param>
    /// <param name="flags">Query flags.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static partial int ReadMotionContrast(uint action, uint parameter, ref MotionContrast contrast, uint flags);

    /// <summary>Routes animation ticks separately from the recovery and metrics heartbeat.</summary>
    /// <param name="timer">Window timer identifier.</param>
    private void DispatchTimer(nuint timer)
    {
        if (timer == MotionTimer)
        {
            TickPanelMotion();
            return;
        }

        OnTick();
    }

    /// <summary>Honours both native accessibility settings and explicit high contrast.</summary>
    /// <returns>Whether the system permits nonessential movement.</returns>
    private bool MotionAllowed()
    {
        var contrast = new MotionContrast { Size = (uint)Marshal.SizeOf<MotionContrast>() };
        _ = ReadWheelSetting(ClientAreaAnimation, 0, out var enabled, 0);
        var read = ReadMotionContrast(GetHighContrast, contrast.Size, ref contrast, 0);
        return AllowsMotion(_model.Settings.Theme, enabled, read, contrast.Flags);
    }

    /// <summary>Advances without allocating managed objects or blocking the message pump.</summary>
    private void TickPanelMotion()
    {
        if (!_motionActive)
        {
            return;
        }

        var elapsed = Environment.TickCount64 - _motionStarted;
        if (elapsed >= _panelMotion.Duration)
        {
            StopPanelMotion();
            return;
        }

        MovePanel(elapsed);
    }

    /// <summary>Restores the exact target and retires the timer before a hide or disposal.</summary>
    private void StopPanelMotion()
    {
        if (!_motionActive)
        {
            return;
        }

        _ = KillTimer(Bar, MotionTimer);
        _motionActive = false;
        _ = SetWindowPos(Panel, 0, _motionTarget.Left, _motionTarget.Top, 0, 0, MoveOnly);
        PositionPreview();
    }

    /// <summary>Moves the complete native surface, preserving child layout and focus.</summary>
    /// <param name="elapsed">Monotonic elapsed milliseconds.</param>
    private void MovePanel(long elapsed)
    {
        var remaining = _panelMotion.Remaining(elapsed);
        var x = _motionTarget.Left + (int)Math.Round(Math.Sign(_panelMotion.Horizontal) * _palette.Scale(Math.Abs(_panelMotion.Horizontal)) * remaining);
        var y = _motionTarget.Top + (int)Math.Round(Math.Sign(_panelMotion.Vertical) * _palette.Scale(Math.Abs(_panelMotion.Vertical)) * remaining);
        _ = SetWindowPos(Panel, 0, x, y, 0, 0, MoveOnly);
        PositionPreview();
    }

    /// <summary>Native HIGHCONTRAST layout.</summary>
    [StructLayout(LayoutKind.Sequential, Size = ContrastSize)]
    private struct MotionContrast
    {
        /// <summary>Gets or sets the byte count.</summary>
        internal uint Size { get; set; }

        /// <summary>Gets or sets the accessibility flags.</summary>
        internal uint Flags { get; set; }
    }
}
