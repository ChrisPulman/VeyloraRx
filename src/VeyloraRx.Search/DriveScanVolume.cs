// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search;

/// <summary>Defers per-volume operating system probes so one failure remains isolated.</summary>
/// <param name="Root">Gets the volume root.</param>
/// <param name="Type">Gets the volume type.</param>
/// <param name="Ready">Tests whether the volume is connected and ready.</param>
internal readonly record struct DriveScanVolume(Func<string> Root, Func<DriveType> Type, Func<bool> Ready);
