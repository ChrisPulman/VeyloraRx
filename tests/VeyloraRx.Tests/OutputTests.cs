// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.ComponentModel;
using VeyloraRx.Controls;
using VeyloraRx.Core;
using VeyloraRx.Recovery;

namespace VeyloraRx.Tests;

/// <summary>Verifies live output adjustments without changing a physical sound device.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Bounds asynchronous endpoint checks.</summary>
    private static readonly TimeSpan OutputDeadline = TimeSpan.FromSeconds(5);

    /// <summary>Checks the live controls, pending commands, filtered rows and Windows fallback.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task LiveOutput()
    {
        var trace = await SessionTrace(ExerciseOutput);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Validates replacement, rejected subscription, stale messages and lost access.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task OutputReplacement()
    {
        using var first = new Playback("first") { RejectRelease = true };
        using var second = new Playback("second");
        using var rejected = new Playback("rejected") { RejectSubscription = true };
        var selected = first;
        var inbox = new ConcurrentQueue<Action>();
        var shown = new List<OutputReading>();
        var monitor = new OutputMonitor(() => selected, id => selected.Id == id, inbox.Enqueue, shown.Add);
        try
        {
            monitor.RequestOutput();
            await Assert.That(SpinWait.SpinUntil(() => !inbox.IsEmpty, OutputDeadline)).IsTrue();
            selected = second;
            monitor.RequestOutput(first.Id, AudioChange.Mute);
            await Assert.That(SpinWait.SpinUntil(() => second.Reads > 0, OutputDeadline)).IsTrue();
            monitor.Wake();
            await Assert.That(SpinWait.SpinUntil(() => second.Reads > 1, OutputDeadline)).IsTrue();
            await Assert.That(inbox.Count).IsEqualTo(1);
            await Assert.That(inbox.TryDequeue(out var deliver)).IsTrue();
            deliver!();
            await Assert.That(shown[0].Device).IsEqualTo(second.Id);
            await Assert.That(second.Writes).IsZero();
            await Assert.That(first.Released).IsTrue();
            selected = rejected;
            monitor.Wake();
            await Assert.That(SpinWait.SpinUntil(() => !inbox.IsEmpty, OutputDeadline)).IsTrue();
            await Assert.That(rejected.Released).IsTrue();
            await Assert.That(inbox.TryDequeue(out deliver)).IsTrue();
            deliver!();
            await Assert.That(shown[^1].Notice).IsEqualTo("Output unavailable");
            monitor.RequestOutput();
            await Assert.That(SpinWait.SpinUntil(() => !inbox.IsEmpty, OutputDeadline)).IsTrue();
            monitor.Hide();
            await Assert.That(inbox.TryDequeue(out deliver)).IsTrue();
            deliver!();
            const int Delivered = 2;
            await Assert.That(shown.Count).IsEqualTo(Delivered);
        }
        finally
        {
            monitor.Dispose();
            monitor.Dispose();
            await monitor.Completion.WaitAsync(OutputDeadline);
        }
    }

    /// <summary>Invalidates queued work during identity verification.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task OutputCancellation()
    {
        using var entered = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        using var endpoint = new Playback("cancel");
        var inbox = new ConcurrentQueue<Action>();
        var monitor = new OutputMonitor(
            () => endpoint,
            _ =>
            {
                entered.Set();
                return resume.Wait(OutputDeadline);
            },
            inbox.Enqueue,
            static _ => { });
        try
        {
            monitor.RequestOutput();
            await Assert.That(SpinWait.SpinUntil(() => !inbox.IsEmpty, OutputDeadline)).IsTrue();
            monitor.RequestOutput(endpoint.Id, AudioChange.Louder);
            await Assert.That(entered.Wait(OutputDeadline)).IsTrue();
            monitor.Hide();
            resume.Set();
            await Assert.That(SpinWait.SpinUntil(() => endpoint.Released, OutputDeadline)).IsTrue();
            await Assert.That(endpoint.Writes).IsZero();
        }
        finally
        {
            resume.Set();
            monitor.Dispose();
            monitor.Dispose();
            await monitor.Completion.WaitAsync(OutputDeadline);
        }
    }

    /// <summary>Runs all UI commands in an isolated session.</summary>
    /// <returns>Observed transitions.</returns>
    private static List<string> ExerciseOutput()
    {
        const int Raise = 2;
        const int External = 77;
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var endpoint = new Playback("speakers");
        var launch = string.Empty;
        using var host = new Desktop(model, recovery) { OpenOutput = () => endpoint, CurrentOutput = static _ => true, ExecuteControl = id => launch = id };
        host.Prepare(true);
        var trace = new List<string>();
        model.State.Open(ShellPage.Controls);
        host.AcceptSelection(0);
        trace.Add((endpoint.Writes == 0).ToString());
        trace.Add(WaitOutput(host, () => model.Output.Device == endpoint.Id).ToString());
        trace.Add((TileText.Action(model.Rows[0]) == "Apply" && TileText.Icon(model.Rows[0]).Length > 0).ToString());
        trace.Add(TileText.Hint(model.Rows[0]).Contains("default", StringComparison.Ordinal).ToString());
        host.AcceptSelection(0);
        trace.Add(WaitOutput(host, () => model.Output.Muted).ToString());
        host.AcceptSelection(0);
        trace.Add(WaitOutput(host, () => model.Output.Device is not null && !model.Output.Muted).ToString());
        model.State.SetQuery("louder");
        model.State.Select(Raise);
        host.AcceptSelection(0);
        trace.Add(WaitOutput(host, () => model.Output.Percent > Playback.Initial).ToString());
        model.State.Select(1);
        host.AcceptSelection(0);
        trace.Add(WaitOutput(host, () => model.Output.Percent == Playback.Initial).ToString());
        model.State.SetQuery("task manager");
        endpoint.External(External);
        trace.Add(WaitOutput(host, () => model.Output.Percent == External).ToString());
        model.State.SetQuery("no results here");
        endpoint.External(Playback.Initial);
        trace.Add(WaitOutput(host, () => model.Output.Percent == Playback.Initial).ToString());
        model.State.SetQuery(string.Empty);
        endpoint.Deny = true;
        host.AcceptSelection(0);
        trace.Add(WaitOutput(host, () => TileText.Hint(model.Rows[0]) == "Access denied").ToString());
        host.AcceptSelection(0);
        trace.Add((launch == "sound" && !model.State.IsOpen).ToString());
        return trace;
    }

    /// <summary>Drains only this desktop's inbox until a reading arrives.</summary>
    /// <param name="host">Private host.</param>
    /// <param name="ready">Expected state.</param>
    /// <returns>Whether the transition completed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool WaitOutput(Desktop host, Func<bool> ready) =>
        SpinWait.SpinUntil(
            () =>
            {
                host.Drain();
                return ready();
            },
            OutputDeadline);

    /// <summary>Fake endpoint retaining only a borrowed callback during its subscription.</summary>
    /// <param name="id">Endpoint identity.</param>
    private sealed class Playback(string id) : IAudioEndpoint
    {
        /// <summary>Initial observed level.</summary>
        internal const int Initial = 43;

        /// <summary>Registered callback.</summary>
        private nint _callback;

        /// <summary>Read count.</summary>
        private int _reads;

        /// <summary>Current volume.</summary>
        private int _level = Initial;

        /// <summary>Current mute state.</summary>
        private bool _muted;

        /// <summary>Release observation.</summary>
        private int _released;

        /// <inheritdoc/>
        public string Id => id;

        /// <summary>Gets the read count.</summary>
        internal int Reads => Volatile.Read(ref _reads);

        /// <summary>Gets the mutation count.</summary>
        internal int Writes { get; private set; }

        /// <summary>Gets whether the worker released this endpoint.</summary>
        internal bool Released => Volatile.Read(ref _released) != 0;

        /// <summary>Gets whether to reject callback registration.</summary>
        internal bool RejectSubscription { get; init; }

        /// <summary>Gets whether to reject callback removal.</summary>
        internal bool RejectRelease { get; init; }

        /// <summary>Gets or sets whether mutation is denied.</summary>
        internal bool Deny { get; set; }

        /// <inheritdoc/>
        public (int Percent, bool Muted) Read()
        {
            _ = Interlocked.Increment(ref _reads);
            return (Volatile.Read(ref _level), _muted);
        }

        /// <inheritdoc/>
        public void Apply(AudioChange change)
        {
            Writes++;
            if (Deny)
            {
                throw new Win32Exception(unchecked((int)0x80070005));
            }

            _muted = change == AudioChange.Mute;
            _level += change switch { AudioChange.Louder => 1, AudioChange.Quieter => -1, _ => 0 };
        }

        /// <inheritdoc/>
        public void Subscribe(nint callback)
        {
            if (RejectSubscription)
            {
                throw new Win32Exception();
            }

            _callback = callback;
        }

        /// <inheritdoc/>
        public void Unsubscribe(nint callback)
        {
            _callback = 0;
            if (RejectRelease)
            {
                throw new Win32Exception();
            }
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Volatile.Write(ref _released, 1);

        /// <summary>Delivers a native notification from another thread.</summary>
        /// <param name="level">Simulated external volume.</param>
        internal unsafe void External(int level)
        {
            ArgumentOutOfRangeException.ThrowIfZero(_callback);
            const int Notify = 3;
            Volatile.Write(ref _level, level);
            _ = ((delegate* unmanaged[Stdcall]<nint, nint, int>)(*(nint**)_callback)[Notify])(_callback, 0);
        }
    }
}
