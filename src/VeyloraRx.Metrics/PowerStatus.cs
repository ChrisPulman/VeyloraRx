// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Metrics;

/// <summary>Battery and AC status.</summary>
/// <param name="BatteryPercent">Battery percentage or -1.</param>
/// <param name="OnAcPower">Whether AC power is present.</param>
internal readonly record struct PowerStatus(int BatteryPercent, bool OnAcPower);
