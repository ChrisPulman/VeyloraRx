// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Represents an integer rectangle in screen coordinates.</summary>
/// <param name="Left">The inclusive left perimeter.</param>
/// <param name="Top">The inclusive top perimeter.</param>
/// <param name="Right">The exclusive right perimeter.</param>
/// <param name="Bottom">The exclusive bottom perimeter.</param>
internal readonly record struct LayoutRectangle(int Left, int Top, int Right, int Bottom);
