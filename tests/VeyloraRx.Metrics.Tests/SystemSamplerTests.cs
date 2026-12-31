// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.ComponentModel;
using System.Runtime.CompilerServices;
using VeyloraRx.Metrics;

namespace VeyloraRx.Metrics.Tests;

/// <summary>Tests system sampling.</summary>
public class SystemSamplerTests
{
    /// <summary>Checks consecutive readings and an unchanged interval.</summary>
    /// <param name="idle">Initial idle time.</param>
    /// <param name="kernel">Initial kernel time.</param>
    /// <param name="nextIdle">Next idle time.</param>
    /// <param name="nextKernel">Next kernel time.</param>
    /// <param name="nextUser">Next user time.</param>
    /// <param name="memory">Memory usage.</param>
    /// <param name="expectedCpu">Expected utilization.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(100UL, 200UL, 130UL, 250UL, 150UL, 42, 70)]
    public async Task SamplesFromSuccessiveIntervals(ulong idle, ulong kernel, ulong nextIdle, ulong nextKernel, ulong nextUser, int memory, int expectedCpu)
    {
        var source = new FakeSource { Times = new(idle, kernel, idle), Memory = memory, Power = new(memory, true) };
        var sampler = new SystemSampler(source);
        await Assert.That(sampler.Read()).IsEqualTo(new(0, memory, memory, true));
        source.Times = new(nextIdle, nextKernel, nextUser);
        source.Power = new(-1, false);
        await Assert.That(sampler.Read()).IsEqualTo(new(expectedCpu, memory, -1, false));
        await Assert.That(sampler.Read().CpuPercent).IsEqualTo(0);
    }

    /// <summary>Checks that a counter reset starts a fresh interval.</summary>
    /// <param name="idle">New idle time.</param>
    /// <param name="kernel">New kernel time.</param>
    /// <param name="user">New user time.</param>
    /// <param name="initialIdle">Previous idle time.</param>
    /// <param name="initialKernel">Previous kernel time.</param>
    /// <param name="initialUser">Previous user time.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(99UL, 200UL, 100UL, 100UL, 200UL, 100UL)]
    [Arguments(100UL, 199UL, 100UL, 100UL, 200UL, 100UL)]
    [Arguments(100UL, 200UL, 99UL, 100UL, 200UL, 100UL)]
    public async Task CounterResetRestartsInterval(ulong idle, ulong kernel, ulong user, ulong initialIdle, ulong initialKernel, ulong initialUser)
    {
        var source = new FakeSource { Times = new(initialIdle, initialKernel, initialUser) };
        var sampler = new SystemSampler(source);
        _ = sampler.Read();
        source.Times = new(idle, kernel, user);
        await Assert.That(sampler.Read().CpuPercent).IsEqualTo(0);
    }

    /// <summary>Checks a failed snapshot preserves the baseline.</summary>
    /// <param name="initial">Initial CPU time.</param>
    /// <param name="failedIdle">Idle time at the failed read.</param>
    /// <param name="failedTime">CPU time at the failed read.</param>
    /// <param name="finalIdle">Idle time at the next successful read.</param>
    /// <param name="finalTime">CPU time at the next successful read.</param>
    /// <param name="expectedCpu">Expected utilization.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(100UL, 50UL, 150UL, 60UL, 200UL, 70)]
    public async Task FailedSnapshotDoesNotAdvanceCpuBaseline(ulong initial, ulong failedIdle, ulong failedTime, ulong finalIdle, ulong finalTime, int expectedCpu)
    {
        var source = new FakeSource { Times = new(0, initial, initial) };
        var sampler = new SystemSampler(source);
        _ = sampler.Read();
        source.Times = new(failedIdle, failedTime, failedTime);
        source.Fail = true;
        await Assert.That(() => sampler.Read()).Throws<InvalidOperationException>();
        source.Fail = false;
        source.Times = new(finalIdle, finalTime, finalTime);
        await Assert.That(sampler.Read().CpuPercent).IsEqualTo(expectedCpu);
    }

    /// <summary>Checks the live Windows APIs return values in range.</summary>
    /// <param name="maximum">Maximum percentage.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(100)]
    public async Task ReadsActualWindowsStatus(int maximum)
    {
        var sampler = new SystemSampler();
        var sample = sampler.Read();
        var next = sampler.Read();
        await Assert.That(sample.CpuPercent).IsEqualTo(0);
        await Assert.That(next.CpuPercent >= 0 && next.CpuPercent <= maximum).IsTrue();
        await Assert.That(sample.MemoryPercent >= 0 && sample.MemoryPercent <= maximum).IsTrue();
        await Assert.That(sample.BatteryPercent >= -1 && sample.BatteryPercent <= maximum).IsTrue();
    }

    /// <summary>Checks errors from each Windows call are surfaced.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task NativeFailuresAreReported()
    {
        var api = new FakeWindowsApi { Success = false };
        var source = new WindowsSystemMetricsSource(api);
        await Assert.That(() => source.GetCpuTimes()).Throws<Win32Exception>();
        await Assert.That(() => source.GetMemoryPercent()).Throws<Win32Exception>();
        await Assert.That(() => source.GetPowerStatus()).Throws<Win32Exception>();
    }

    /// <summary>Checks battery flags and unknown charge interpretation.</summary>
    /// <param name="ac">AC status byte.</param>
    /// <param name="flags">Battery flag byte.</param>
    /// <param name="charge">Charge byte.</param>
    /// <param name="expectedCharge">Expected charge.</param>
    /// <param name="expectedAc">Expected AC state.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments((byte)1, (byte)0, (byte)70, 70, true)]
    [Arguments((byte)0, (byte)128, (byte)70, -1, false)]
    [Arguments((byte)255, (byte)255, (byte)255, -1, false)]
    public async Task InterpretsPowerStatus(byte ac, byte flags, byte charge, int expectedCharge, bool expectedAc)
    {
        var api = new FakeWindowsApi { Success = true, Ac = ac, Flags = flags, Charge = charge };
        var source = new WindowsSystemMetricsSource(api);
        await Assert.That(source.GetPowerStatus()).IsEqualTo(new(expectedCharge, expectedAc));
        await Assert.That(source.GetCpuTimes()).IsEqualTo(default(CpuTimes));
        await Assert.That(source.GetMemoryPercent()).IsEqualTo(0);
    }

    /// <summary>A controllable Windows API.</summary>
    private sealed class FakeWindowsApi : IWindowsMetricsApi
    {
        /// <summary>Gets or sets whether the calls succeed.</summary>
        public bool Success { get; set; }

        /// <summary>Gets or sets AC status.</summary>
        public byte Ac { get; set; }

        /// <summary>Gets or sets battery flags.</summary>
        public byte Flags { get; set; }

        /// <summary>Gets or sets battery charge.</summary>
        public byte Charge { get; set; }

        /// <inheritdoc />
        public bool GetCpuTimes(out CpuTimes value)
        {
            value = default;
            return Success;
        }

        /// <inheritdoc />
        public bool GetMemoryPercent(out int value)
        {
            value = 0;
            return Success;
        }

        /// <inheritdoc />
        public bool GetPowerStatus(out byte ac, out byte flags, out byte charge)
        {
            ac = Ac;
            flags = Flags;
            charge = Charge;
            return Success;
        }
    }

    /// <summary>A controllable system source.</summary>
    private sealed class FakeSource : ISystemMetricsSource
    {
        /// <summary>Gets or sets the CPU readings.</summary>
        public CpuTimes Times { get; set; }

        /// <summary>Gets or sets the memory reading.</summary>
        public int Memory { get; set; }

        /// <summary>Gets or sets the power reading.</summary>
        public PowerStatus Power { get; set; }

        /// <summary>Gets or sets a value indicating whether memory reads fail.</summary>
        public bool Fail { get; set; }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public CpuTimes GetCpuTimes() => Times;

        /// <inheritdoc />
        public int GetMemoryPercent() => Fail ? throw new InvalidOperationException() : Memory;

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PowerStatus GetPowerStatus() => Power;
    }
}
