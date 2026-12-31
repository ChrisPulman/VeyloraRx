// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>A monitor snapshot in physical screen coordinates.</summary>
/// <param name="Handle">Native monitor handle, valid for the current topology.</param>
/// <param name="Name">Windows display device name.</param>
/// <param name="Bounds">Complete monitor rectangle.</param>
/// <param name="WorkArea">Usable work area rectangle.</param>
/// <param name="Dpi">Effective horizontal DPI.</param>
/// <param name="Primary">Whether this is the primary monitor.</param>
[System.Diagnostics.DebuggerDisplay("{Name}: {Bounds}, DPI {Dpi}")]
public readonly record struct DisplayMonitor(long Handle, string Name, DisplayBounds Bounds, DisplayBounds WorkArea, int Dpi, bool Primary);
