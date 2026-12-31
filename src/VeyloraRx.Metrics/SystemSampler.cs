// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.ComponentModel;

namespace VeyloraRx.Metrics;

/// <summary>Reads Windows CPU, physical memory and power status.</summary>
[System.Diagnostics.DebuggerDisplay("SystemSampler: {_source}")]
public sealed class SystemSampler
{
    /// <summary>The source of native readings.</summary>
    private readonly ISystemMetricsSource _source;

    /// <summary>Serializes access to the interval baseline.</summary>
    private readonly Lock _sync = new();

    /// <summary>The preceding successful reading.</summary>
    private CpuTimes? _previous;

    /// <summary>Initializes a new instance of the <see cref="SystemSampler"/> class.</summary>
    public SystemSampler()
        : this(new WindowsSystemMetricsSource())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SystemSampler"/> class.</summary>
    /// <param name="source">The source to read.</param>
    internal SystemSampler(ISystemMetricsSource source) => _source = source;

    /// <summary>Reads a system snapshot. CPU use is calculated from consecutive successful reads.</summary>
    /// <returns>A snapshot of system resource and power status.</returns>
    /// <exception cref="Win32Exception">A Windows system call failed.</exception>
    public SystemSample Read()
    {
        lock (_sync)
        {
            var times = _source.GetCpuTimes();
            var memory = _source.GetMemoryPercent();
            var power = _source.GetPowerStatus();
            var cpu = CalculateCpuPercent(_previous, times);
            _previous = times;
            return new(cpu, memory, power.BatteryPercent, power.OnAcPower);
        }
    }

    /// <summary>Calculates utilization between two readings.</summary>
    /// <param name="previous">The preceding reading.</param>
    /// <param name="current">The current reading.</param>
    /// <returns>The utilization percentage.</returns>
    private static int CalculateCpuPercent(CpuTimes? previous, CpuTimes current)
    {
        const int PercentScale = 100;
        if (previous is not { } prior || current.Idle < prior.Idle || current.Kernel < prior.Kernel || current.User < prior.User)
        {
            return 0;
        }

        var idle = current.Idle - prior.Idle;
        var total = (double)(current.Kernel - prior.Kernel) + (current.User - prior.User);
        return total == 0 ? 0 : (int)Math.Clamp(Math.Round((total - idle) * PercentScale / total), 0, PercentScale);
    }
}
