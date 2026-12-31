// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>A native button with a text name for accessibility and a Fluent visual.</summary>
/// <param name="Title">Accessible label.</param>
/// <param name="Icon">Optional symbol.</param>
/// <param name="Bounds">Physical client coordinates.</param>
/// <param name="Active">Current tab, location or option.</param>
/// <param name="IconOnly">Render a compact button.</param>
internal readonly record struct ExplorerCell(string Title, string Icon, NativeRect Bounds, bool Active = false, bool IconOnly = false);
