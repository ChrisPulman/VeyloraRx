// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Settings;

/// <summary>Opaque sRGB theme tokens.</summary>
/// <param name="Background">Background color.</param>
/// <param name="Foreground">Text color.</param>
/// <param name="Accent">Accent color.</param>
[System.Diagnostics.DebuggerDisplay("{Background} {Foreground} {Accent}")]
public sealed record ThemePalette(string Background, string Foreground, string Accent);
