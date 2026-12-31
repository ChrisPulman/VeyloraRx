// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;

namespace VeyloraRx.Metrics;

/// <summary>A bounded, in-memory history of system samples.</summary>
/// <remarks>Operations do not allocate after construction. Callers must synchronize concurrent access.</remarks>
[System.Diagnostics.DebuggerDisplay("Count = {Count}, Capacity = {Capacity}")]
public sealed class SystemSampleHistory
{
    /// <summary>The default number of retained samples.</summary>
    private const int DefaultCapacity = 30;

    /// <summary>Retained samples.</summary>
    private readonly SystemSample[] _samples;

    /// <summary>Index to overwrite on the next insertion.</summary>
    private int _next;

    /// <summary>Sum of retained CPU percentages.</summary>
    private long _cpuSum;

    /// <summary>Sum of retained memory percentages.</summary>
    private long _memorySum;

    /// <summary>Initializes a new instance of the <see cref="SystemSampleHistory"/> class with room for 30 samples.</summary>
    public SystemSampleHistory()
        : this(DefaultCapacity)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SystemSampleHistory"/> class.</summary>
    /// <param name="capacity">Maximum number of samples retained.</param>
    /// <exception cref="ArgumentOutOfRangeException">The capacity is not positive.</exception>
    public SystemSampleHistory(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _samples = new SystemSample[capacity];
    }

    /// <summary>Gets the maximum number of samples retained.</summary>
    public int Capacity => _samples.Length;

    /// <summary>Gets the number of retained samples.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the newest sample, or null when empty.</summary>
    public SystemSample? Newest => Count == 0 ? null : _samples[_next == 0 ? Capacity - 1 : _next - 1];

    /// <summary>Gets the mean CPU utilization, or zero when empty.</summary>
    public double AverageCpuPercent => Count == 0 ? 0 : (double)_cpuSum / Count;

    /// <summary>Gets the mean memory utilization, or zero when empty.</summary>
    public double AverageMemoryPercent => Count == 0 ? 0 : (double)_memorySum / Count;

    /// <summary>Adds a sample, replacing the oldest when full.</summary>
    /// <param name="sample">The sample to retain.</param>
    public void Add(SystemSample sample)
    {
        if (Count == Capacity)
        {
            _cpuSum -= _samples[_next].CpuPercent;
            _memorySum -= _samples[_next].MemoryPercent;
        }
        else
        {
            Count++;
        }

        _samples[_next] = sample;
        _cpuSum += sample.CpuPercent;
        _memorySum += sample.MemoryPercent;
        _next = (_next + 1) % Capacity;
    }

    /// <summary>Writes the latest CPU samples, oldest first, as percentage-scaled blocks.</summary>
    /// <param name="destination">The destination for the sparkline.</param>
    /// <returns>The number of characters written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int WriteCpuSparkline(Span<char> destination) => WriteSparkline(destination, true);

    /// <summary>Writes the latest memory samples, oldest first, as percentage-scaled blocks.</summary>
    /// <param name="destination">The destination for the sparkline.</param>
    /// <returns>The number of characters written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int WriteMemorySparkline(Span<char> destination) => WriteSparkline(destination, false);

    /// <summary>Writes the latest samples for one metric.</summary>
    /// <param name="destination">The output buffer.</param>
    /// <param name="cpu">Whether to write CPU rather than memory.</param>
    /// <returns>The number of characters written.</returns>
    private int WriteSparkline(Span<char> destination, bool cpu)
    {
        const string Blocks = "▁▂▃▄▅▆▇█";
        const int PercentScale = 100;
        var length = Math.Min(Count, destination.Length);
        var start = _next - length;
        if (start < 0)
        {
            start += Capacity;
        }

        for (var i = 0; i < length; i++)
        {
            var sample = _samples[start];
            var percent = Math.Clamp(cpu ? sample.CpuPercent : sample.MemoryPercent, 0, PercentScale);
            destination[i] = Blocks[(percent * (Blocks.Length - 1)) / PercentScale];
            start = start == Capacity - 1 ? 0 : start + 1;
        }

        return length;
    }
}
