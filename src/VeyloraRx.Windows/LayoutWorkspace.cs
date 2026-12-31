// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Captures eligible targets and one monitor's coordinate space.</summary>
/// <param name="Monitor">The monitor identity.</param>
/// <param name="Area">The available screen perimeter.</param>
/// <param name="OffsetX">The horizontal screen-to-workspace adjustment.</param>
/// <param name="OffsetY">The vertical screen-to-workspace adjustment.</param>
/// <param name="Targets">The eligible tasks in catalogue order.</param>
[System.Diagnostics.DebuggerDisplay("{Targets.Count} workspace targets")]
internal sealed record LayoutWorkspace(long Monitor, LayoutRectangle Area, int OffsetX, int OffsetY, IReadOnlyList<LayoutTarget> Targets);
