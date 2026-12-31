// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Defines monitor and placement calls independently of user task policy.</summary>
internal interface ILayoutNativeApi
{
    /// <summary>Reads foreground selection.</summary>
    /// <returns>The current foreground handle.</returns>
    nint Foreground();

    /// <summary>Validates a preferred anchor.</summary>
    /// <param name="window">The candidate handle.</param>
    /// <returns>Whether it identifies a live window.</returns>
    bool IsWindow(nint window);

    /// <summary>Finds the nearest monitor.</summary>
    /// <param name="window">The candidate handle.</param>
    /// <returns>The monitor identity.</returns>
    long Monitor(nint window);

    /// <summary>Reads monitor coordinates.</summary>
    /// <param name="monitor">The monitor identity.</param>
    /// <param name="information">The monitor and work area.</param>
    /// <returns>Whether the query succeeded.</returns>
    bool ReadMonitor(long monitor, out NativeMethods.MonitorInfo information);

    /// <summary>Reads a complete restoration snapshot.</summary>
    /// <param name="window">The target window.</param>
    /// <param name="placement">The complete native placement.</param>
    /// <returns>Whether the query succeeded.</returns>
    bool ReadPlacement(nint window, out NativeMethods.WindowPlacement placement);

    /// <summary>Writes a complete placement.</summary>
    /// <param name="window">The target window.</param>
    /// <param name="placement">The requested native placement.</param>
    /// <returns>Whether Windows accepted the request.</returns>
    bool SetPlacement(nint window, NativeMethods.WindowPlacement placement);

    /// <summary>Reads task identity.</summary>
    /// <param name="window">The target window.</param>
    /// <returns>The owning process identifier.</returns>
    uint GetProcessId(nint window);

    /// <summary>Reads live minimization state.</summary>
    /// <param name="window">The target window.</param>
    /// <returns>Whether the task is minimized.</returns>
    bool IsMinimized(nint window);

    /// <summary>Checks the documented tool-window placement coordinate exception.</summary>
    /// <param name="window">The target window.</param>
    /// <returns>Whether placement coordinates are screen coordinates.</returns>
    bool UsesScreenCoordinates(nint window);
}
