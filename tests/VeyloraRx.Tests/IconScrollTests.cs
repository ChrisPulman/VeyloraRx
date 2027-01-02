// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Measures native icon repaint pressure in two independent file browsers.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Counts list paints only on the private desktop thread.</summary>
    [ThreadStatic]
    private static int _scrollPaints;

    /// <summary>Exercises repeated forward and reverse scrolling while servicing icon notifications.</summary>
    /// <param name="churn">Append test files during scrolling and service watcher updates.</param>
    /// <param name="suffix">Shared association or distinct path keys.</param>
    /// <returns>Asynchronous navigation and paint assertions.</returns>
    [Test]
    [Arguments(false, ".txt")]
    [Arguments(true, ".txt")]
    [Arguments(false, ".veytest")]
    [Arguments(true, ".veytest")]
    public async Task RepeatedNativeIconScrolling(bool churn, string suffix)
    {
        var trace = await SessionTrace(() => MeasureIconScrolling(churn, suffix));
        await TestContext.Current!.OutputWriter.WriteLineAsync(trace);
        await Assert.That(trace).StartsWith("True|True|");
    }

    /// <summary>Scrolls two separate folders containing more targets than the shared cache.</summary>
    /// <param name="churn">Whether to add files during the run.</param>
    /// <param name="suffix">Extension for all test files.</param>
    /// <returns>Navigation checks and sample statistics.</returns>
    private static unsafe List<string> MeasureIconScrolling(bool churn, string suffix)
    {
        const int Files = 120;
        const int Steps = 80;
        const int Rounds = 3;
        const int Directions = 2;
        const uint Top = 0x018E;
        using var fixture = new FilesFixture();
        for (var index = 0; index < Files; index++)
        {
            var name = $"scan-{index:D3}{suffix}";
            File.WriteAllText(Path.Join(fixture.Data, name), string.Empty);
            File.WriteAllText(Path.Join(fixture.Child, name), string.Empty);
        }

        using var first = fixture.Host.OpenExplorer(fixture.Data);
        using var second = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, first, Files + Directions);
        WaitBrowser(fixture, second, Files);
        var left = GetDlgItem(first.Window, Desktop.FolderList);
        var right = GetDlgItem(second.Window, Desktop.FolderList);
        var callback = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nuint, nuint, nint>)&CountScrollPaint;
        var attached = NativeMethods.SetWindowSubclass(left, callback, 1, 0) != 0 && NativeMethods.SetWindowSubclass(right, callback, 1, 0) != 0;
        _scrollPaints = 0;
        var samples = new long[Steps * Directions * Rounds * Directions];
        var moved = true;
        var additions = 0;
        var start = Stopwatch.GetTimestamp();
        for (var index = 0; index < samples.Length; index++)
        {
            if (churn)
            {
                if (index % Steps == 0)
                {
                    additions++;
                    var name = $"z-{additions}{suffix}";
                    File.WriteAllText(Path.Join(fixture.Data, name), string.Empty);
                    File.WriteAllText(Path.Join(fixture.Child, name), string.Empty);
                }

                fixture.Host.Drain();
            }

            var list = (index & 1) == 0 ? left : right;
            var down = (index / (Steps * Directions) & 1) == 0;
            var offset = index / Directions % Steps;
            var previous = down ? offset : Steps - offset;
            moved &= SendMessage(list, Top, 0, 0) == previous;
            samples[index] = ScrollSample(fixture.Host.Panel, list, down);
            moved &= SendMessage(list, Top, 0, 0) == previous + (down ? 1 : -1);
        }

        var duration = Stopwatch.GetElapsedTime(start);
        WaitBrowser(fixture, first, Files + Directions + additions);
        WaitBrowser(fixture, second, Files + additions);
        Array.Sort(samples);
        const int Percentile = 95;
        const int Hundred = 100;
        var p95 = Stopwatch.GetElapsedTime(0, samples[samples.Length * Percentile / Hundred]);
        return [moved.ToString(), (attached && _scrollPaints > 0).ToString(),
            $"suffix={suffix} additions={additions} inputs={samples.Length} paints={_scrollPaints} elapsed_ms={duration.TotalMilliseconds:F1} p95_ms={p95.TotalMilliseconds:F3}"];
    }

    /// <summary>Services one icon wakeup and times one native line scroll through list painting.</summary>
    /// <param name="panel">Inbox for shared icon notifications.</param>
    /// <param name="list">Selected native file list.</param>
    /// <param name="down">Whether to advance one row.</param>
    /// <returns>Elapsed stopwatch ticks.</returns>
    private static unsafe long ScrollSample(nint panel, nint list, bool down)
    {
        const uint Scroll = 0x0115;
        NativeMessage message;
        if (NativeMethods.PeekMessageW((nint)(&message), panel, Desktop.IconsMessage, Desktop.IconsMessage, 1) != 0)
        {
            _ = DispatchMessage(message);
        }

        var start = Stopwatch.GetTimestamp();
        _ = SendMessage(list, Scroll, down ? (nuint)1 : 0, 0);
        _ = UpdateWindow(list);
        return Stopwatch.GetTimestamp() - start;
    }

    /// <summary>Observes list paints without changing message delivery.</summary>
    /// <param name="window">Private list.</param>
    /// <param name="message">Native event.</param>
    /// <param name="word">Word argument.</param>
    /// <param name="data">Long argument.</param>
    /// <param name="identity">Subclass identity.</param>
    /// <param name="reference">Unused reference data.</param>
    /// <returns>Default control response.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static nint CountScrollPaint(nint window, uint message, nuint word, nint data, nuint identity, nuint reference)
    {
        const uint Paint = 0x000F;
        if (message == Paint)
        {
            _scrollPaints++;
        }

        return NativeMethods.DefSubclassProc(window, message, word, data);
    }

    /// <summary>Test-only hooks owned by the lifetime of the private lists.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Registers a thread-local observer until the list is destroyed.</summary>
        /// <param name="window">List handle.</param>
        /// <param name="callback">Observer address.</param>
        /// <param name="identity">Observer ID.</param>
        /// <param name="reference">Reference data.</param>
        /// <returns>Nonzero on registration.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("comctl32.dll")]
        internal static partial int SetWindowSubclass(nint window, nint callback, nuint identity, nuint reference);

        /// <summary>Continues normal window dispatch.</summary>
        /// <param name="window">List handle.</param>
        /// <param name="message">Message identifier.</param>
        /// <param name="word">Word argument.</param>
        /// <param name="data">Long argument.</param>
        /// <returns>Native message result.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("comctl32.dll")]
        internal static partial nint DefSubclassProc(nint window, uint message, nuint word, nint data);
    }
}
