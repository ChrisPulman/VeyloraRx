// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VeyloraRx.Metrics;

/// <summary>Reads system metrics from Windows.</summary>
internal sealed class WindowsSystemMetricsSource : ISystemMetricsSource
{
    /// <summary>The Windows API boundary.</summary>
    private readonly IWindowsMetricsApi _api;

    /// <summary>Initializes a new instance of the <see cref="WindowsSystemMetricsSource"/> class.</summary>
    public WindowsSystemMetricsSource()
        : this(new WindowsMetricsApi())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsSystemMetricsSource"/> class.</summary>
    /// <param name="api">The API boundary.</param>
    internal WindowsSystemMetricsSource(IWindowsMetricsApi api) => _api = api;

    /// <inheritdoc />
    public CpuTimes GetCpuTimes() => _api.GetCpuTimes(out var value) ? value : throw new Win32Exception(Marshal.GetLastPInvokeError());

    /// <inheritdoc />
    public int GetMemoryPercent() => _api.GetMemoryPercent(out var value) ? value : throw new Win32Exception(Marshal.GetLastPInvokeError());

    /// <inheritdoc />
    public PowerStatus GetPowerStatus()
    {
        const int MaxPercent = 100;
        const byte NoBattery = 128;
        if (!_api.GetPowerStatus(out var ac, out var flags, out var charge))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return new(charge <= MaxPercent && (flags & NoBattery) == 0 ? charge : -1, ac == 1);
    }
}
