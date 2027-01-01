// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace VeyloraRx;

/// <summary>Formats one caption per distinct sample across the session's monitors.</summary>
[System.Diagnostics.DebuggerDisplay("{_caption}")]
internal sealed class StatusCaption
{
    /// <summary>Last visible CPU, memory and wall-clock minute.</summary>
    private (int Cpu, int Memory, long Minute) _key = (-1, -1, -1);

    /// <summary>Caption corresponding to the cached key.</summary>
    private string _caption = string.Empty;

    /// <summary>Gets the short clock label shared across taskbars.</summary>
    internal string Clock { get; private set; } = "Calendar";

    /// <summary>Updates the caption only when a visible component changes.</summary>
    /// <param name="cpu">Processor utilization percentage.</param>
    /// <param name="memory">Physical memory load percentage.</param>
    /// <param name="time">Optional local clock sample.</param>
    /// <returns>Shared caption for the current display state.</returns>
    internal string Format(int cpu, int memory, DateTimeOffset? time)
    {
        var minute = time.HasValue ? time.GetValueOrDefault().Ticks / TimeSpan.TicksPerMinute : -1;
        var key = (cpu, memory, minute);
        if (_key.Equals(key))
        {
            return _caption;
        }

        if (_key.Minute != minute)
        {
            Clock = time?.ToString("t", CultureInfo.CurrentCulture) ?? "Calendar";
        }

        _key = key;
        _caption = time is { } stamp
            ? string.Create(CultureInfo.InvariantCulture, $"CPU {cpu}%    RAM {memory}%      {stamp:ddd  HH:mm}")
            : string.Create(CultureInfo.InvariantCulture, $"CPU {cpu}%    RAM {memory}%");
        return _caption;
    }
}
