// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>Physical screen coordinates, with exclusive right and bottom edges.</summary>
/// <param name="Left">Left coordinate.</param>
/// <param name="Top">Top coordinate.</param>
/// <param name="Right">Right coordinate.</param>
/// <param name="Bottom">Bottom coordinate.</param>
[System.Diagnostics.DebuggerDisplay("{Left},{Top},{Right},{Bottom}")]
public readonly record struct DisplayBounds(int Left, int Top, int Right, int Bottom);
