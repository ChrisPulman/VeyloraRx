// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Metrics;

/// <summary>A snapshot of system resource and power status.</summary>
/// <param name="CpuPercent">CPU utilization over the preceding sampling interval, or zero for the first sample.</param>
/// <param name="MemoryPercent">Percentage of physical memory in use.</param>
/// <param name="BatteryPercent">Battery charge percentage, or -1 when unavailable.</param>
/// <param name="OnAcPower">Whether Windows reports that AC power is connected.</param>
[System.Diagnostics.DebuggerDisplay("SystemSample: {ToString(),nq}")]
public readonly record struct SystemSample(int CpuPercent, int MemoryPercent, int BatteryPercent, bool OnAcPower);
