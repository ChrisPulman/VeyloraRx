// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Captures a task identity and its original placement.</summary>
/// <param name="Window">The catalogue task.</param>
/// <param name="Placement">The complete original Windows placement.</param>
/// <param name="ScreenCoordinates">Whether the native tool-window exception applies.</param>
internal readonly record struct LayoutTarget(WindowItem Window, NativeMethods.WindowPlacement Placement, bool ScreenCoordinates);
