// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Metrics;

/// <summary>A source of operating-system resource readings.</summary>
internal interface ISystemMetricsSource
{
    /// <summary>Reads accumulated CPU times.</summary>
    /// <returns>The CPU times.</returns>
    CpuTimes GetCpuTimes();

    /// <summary>Reads physical memory utilization.</summary>
    /// <returns>The percentage in use.</returns>
    int GetMemoryPercent();

    /// <summary>Reads battery and AC power status.</summary>
    /// <returns>The power status.</returns>
    PowerStatus GetPowerStatus();
}
