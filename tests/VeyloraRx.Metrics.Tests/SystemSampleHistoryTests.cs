// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VeyloraRx.Metrics;

namespace VeyloraRx.Metrics.Tests;

/// <summary>Tests bounded system sample history.</summary>
public class SystemSampleHistoryTests
{
    /// <summary>Checks capacity validation and empty history behavior.</summary>
    /// <param name="defaultCapacity">Default capacity.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(30)]
    public async Task EmptyHistoryHasNoSamples(int defaultCapacity)
    {
        await Assert.That(static () => new SystemSampleHistory(0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new SystemSampleHistory(-1)).Throws<ArgumentOutOfRangeException>();
        var history = new SystemSampleHistory();
        var buffer = new[] { 'x' };
        await Assert.That(history.Capacity).IsEqualTo(defaultCapacity);
        await Assert.That(history.Count).IsEqualTo(0);
        await Assert.That(history.Newest).IsNull();
        await Assert.That(history.AverageCpuPercent).IsEqualTo(0D);
        await Assert.That(history.AverageMemoryPercent).IsEqualTo(0D);
        await Assert.That(history.WriteCpuSparkline(buffer)).IsEqualTo(0);
        await Assert.That(history.WriteMemorySparkline(buffer)).IsEqualTo(0);
        await Assert.That(buffer[0]).IsEqualTo('x');
    }

    /// <summary>Checks wraparound, averages and order for both metrics.</summary>
    /// <param name="capacity">History capacity.</param>
    /// <param name="high">Full utilization.</param>
    /// <param name="half">Half utilization.</param>
    /// <param name="quarter">Quarter utilization.</param>
    /// <param name="threeQuarters">Three quarters utilization.</param>
    /// <param name="two">Two retained samples.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(3, 100, 50, 25, 75, 2)]
    public async Task AddReplacesOldestAndWritesRecentSamples(int capacity, int high, int half, int quarter, int threeQuarters, int two)
    {
        var history = new SystemSampleHistory(capacity);
        history.Add(new(0, high, 0, true));
        history.Add(new(half, half, 0, false));
        await Assert.That(history.Count).IsEqualTo(two);
        await Assert.That(history.AverageCpuPercent).IsEqualTo((double)quarter);
        await Assert.That(history.AverageMemoryPercent).IsEqualTo((double)threeQuarters);
        history.Add(new(high, 0, 0, true));
        await Assert.That(history.Newest).IsEqualTo((SystemSample?)new SystemSample(high, 0, 0, true));
        history.Add(new(quarter, threeQuarters, 0, false));
        var cpu = new char[5];
        var memory = new char[2];
        await Assert.That(history.Count).IsEqualTo(capacity);
        await Assert.That(history.Newest).IsEqualTo((SystemSample?)new SystemSample(quarter, threeQuarters, 0, false));
        await Assert.That(history.AverageCpuPercent).IsEqualTo((double)(half + high + quarter) / capacity);
        await Assert.That(history.AverageMemoryPercent).IsEqualTo((double)(half + threeQuarters) / capacity);
        await Assert.That(history.WriteCpuSparkline(cpu)).IsEqualTo(capacity);
        await Assert.That(new string(cpu, 0, capacity)).IsEqualTo("▄█▂");
        await Assert.That(history.WriteMemorySparkline(memory)).IsEqualTo(two);
        await Assert.That(new string(memory)).IsEqualTo("▁▆");
        await Assert.That(history.WriteCpuSparkline(Span<char>.Empty)).IsEqualTo(0);
    }

    /// <summary>Checks one-slot replacement and clamping for display.</summary>
    /// <param name="negative">Below zero.</param>
    /// <param name="aboveMaximum">Above 100 percent.</param>
    /// <param name="cpu">Replacement CPU value.</param>
    /// <param name="memory">Replacement memory value.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(-10, 150, 30, 60)]
    public async Task SparklineClampsPercentages(int negative, int aboveMaximum, int cpu, int memory)
    {
        var history = new SystemSampleHistory(1);
        var buffer = new char[1];
        history.Add(new(negative, aboveMaximum, -1, false));
        await Assert.That(history.WriteCpuSparkline(buffer)).IsEqualTo(1);
        await Assert.That(buffer[0]).IsEqualTo('▁');
        await Assert.That(history.WriteMemorySparkline(buffer)).IsEqualTo(1);
        await Assert.That(buffer[0]).IsEqualTo('█');
        history.Add(new(cpu, memory, -1, false));
        await Assert.That(history.AverageCpuPercent).IsEqualTo((double)cpu);
        await Assert.That(history.AverageMemoryPercent).IsEqualTo((double)memory);
    }
}
