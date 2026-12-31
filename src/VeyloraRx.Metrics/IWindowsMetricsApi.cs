// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Metrics;

/// <summary>The Windows resource API boundary.</summary>
internal interface IWindowsMetricsApi
{
    /// <summary>Reads CPU times.</summary>
    /// <param name="value">The CPU times.</param>
    /// <returns>Whether the read succeeded.</returns>
    bool GetCpuTimes(out CpuTimes value);

    /// <summary>Reads memory utilization.</summary>
    /// <param name="value">The memory percentage.</param>
    /// <returns>Whether the read succeeded.</returns>
    bool GetMemoryPercent(out int value);

    /// <summary>Reads power status.</summary>
    /// <param name="ac">AC status.</param>
    /// <param name="flags">Battery flags.</param>
    /// <param name="charge">Battery charge.</param>
    /// <returns>Whether the read succeeded.</returns>
    bool GetPowerStatus(out byte ac, out byte flags, out byte charge);
}
