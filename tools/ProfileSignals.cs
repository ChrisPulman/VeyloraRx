// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Core/VeyloraRx.Core.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;
using ReactiveUI.Primitives.Signals;

using VeyloraRx.Tools.Signals;

ProfileSignals.Run();

namespace VeyloraRx.Tools.Signals
{
    /// <summary>Compares synchronous UI delivery and subscription ownership costs.</summary>
    internal static class ProfileSignals
    {
        /// <summary>Runs without starting the desktop or opening files.</summary>
        internal static void Run()
        {
            const int Broadcasts = 1_000_000;
            const int Sessions = 100_000;
            using var drives = new Signal<bool>();
            using var icons = new Signal<bool>();
            var views = new Dictionary<nint, Listener>();
            using var lifetime = new DisposableBag();
            const int Pair = 2;
            const int Many = 8;
            foreach (var count in new[] { 1, Pair, Many })
            {
                while (views.Count < count)
                {
                    var view = new Listener();
                    views.Add(views.Count, view);
                    lifetime.Add(drives.Subscribe(view.Receive));
                }

                Measure($"Direct x{count}", Broadcasts, () =>
                {
                    foreach (var view in views.Values)
                    {
                        view.Receive(true);
                    }
                });
                Measure($"Signal x{count}", Broadcasts, () => drives.OnNext(true));
            }

            var target = new Listener();
            Measure("Direct pair", Sessions, () =>
            {
                using var drive = drives.Subscribe(target.Receive);
                using var icon = icons.Subscribe(target.Receive);
            });
            Measure("List pair", Sessions, () =>
            {
                List<IDisposable> list = [];
                list.Add(drives.Subscribe(target.Receive));
                list.Add(icons.Subscribe(target.Receive));
                foreach (var subscription in list)
                {
                    subscription.Dispose();
                }
            });
            Measure("Set pair", Sessions, () =>
            {
                var pair = default(DisposableSet);
                pair.Add(drives.Subscribe(target.Receive));
                pair.Add(icons.Subscribe(target.Receive));
                pair.Dispose();
            });
        }

        /// <summary>Measures managed allocations and elapsed time after warmup.</summary>
        /// <param name="name">Operation label.</param>
        /// <param name="iterations">Number of operations.</param>
        /// <param name="operation">Synchronous workload.</param>
        private static void Measure(string name, int iterations, Action operation)
        {
            const int Warmup = 10_000;
            for (int i = 0; i < Warmup; i++)
            {
                operation();
            }

            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++)
            {
                operation();
            }

            var elapsed = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var output = Console.Out;
            output.Write(name);
            output.WriteLine($" {elapsed / iterations:F2} ns/op {bytes / (double)iterations:F2} B/op");
        }

        /// <summary>Small mutable target shared by both dispatch methods.</summary>
        private sealed class Listener
        {
            /// <summary>Tracks deliveries.</summary>
            private int _count;

            /// <summary>Consumes a drive notification.</summary>
            /// <param name="connected">Whether a drive connected.</param>
            public void Receive(bool connected) => _count += connected ? 1 : -1;
        }
    }
}
