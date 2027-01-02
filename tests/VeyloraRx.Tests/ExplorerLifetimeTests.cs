// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Collects per-process samples after repeated browser teardown.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Measures the same desktop across several pairs of independent file windows.</summary>
    /// <returns>Window lifetime checks and optional verification report.</returns>
    [Test]
    public async Task ExplorerWindowRetention()
    {
        var trace = await SessionTrace(MeasureBrowserLifetime);
        await Assert.That(trace).StartsWith("True|");
        await TestContext.Current!.OutputWriter.WriteLineAsync(trace);
        if (Environment.GetEnvironmentVariable("VEYLORARX_SCROLL_REPORT") is not { Length: > 0 } directory)
        {
            return;
        }

        await using var stream = new FileStream(Path.Join(directory, "retention.txt"), FileMode.CreateNew, FileAccess.Write);
        await using var writer = new StreamWriter(stream);
        await writer.WriteLineAsync(trace);
    }

    /// <summary>Retains one host and its shared caches throughout the sample.</summary>
    /// <returns>Control teardown check followed by baseline, open and closed samples.</returns>
    private static List<string> MeasureBrowserLifetime()
    {
        const int Cycles = 6;
        const int Files = 120;
        const int SettleMilliseconds = 100;
        using var fixture = new FilesFixture();
        using var process = Process.GetCurrentProcess();
        SeedScrollFolders(fixture, Files, ".veytest");
        var trace = new List<string> { SampleBrowserResources(process, "baseline") };
        var closed = true;
        for (var cycle = 0; cycle < Cycles; cycle++)
        {
            var handles = ExerciseWindowPair(fixture, Files + cycle, process, trace);
            fixture.Host.Drain();
            Thread.Sleep(SettleMilliseconds);
            fixture.Host.Drain();
            closed &= fixture.Host.Explorers.Count == 0 && NativeMethods.IsWindow(handles.Left) == 0 && NativeMethods.IsWindow(handles.Right) == 0;
            trace.Add(SampleBrowserResources(process, "closed"));
        }

        trace.Insert(0, closed.ToString());
        return trace;
    }

    /// <summary>Scrolls two windows and waits for externally added files to reach both lists before teardown.</summary>
    /// <param name="fixture">Shared desktop.</param>
    /// <param name="count">Initial file count in each folder.</param>
    /// <param name="process">Current process.</param>
    /// <param name="trace">Resource samples.</param>
    /// <returns>Original list handles.</returns>
    private static (nint Left, nint Right) ExerciseWindowPair(FilesFixture fixture, int count, Process process, List<string> trace)
    {
        const int ExtraRows = 2;
        const int Steps = 80;
        using var first = fixture.Host.OpenExplorer(fixture.Data);
        using var second = fixture.Host.OpenExplorer(fixture.Child);
        WaitBrowser(fixture, first, count + ExtraRows);
        WaitBrowser(fixture, second, count);
        var left = GetDlgItem(first.Window, Desktop.FolderList);
        var right = GetDlgItem(second.Window, Desktop.FolderList);
        long allocated = 0;
        foreach (var down in new[] { true, false })
        {
            for (var index = 0; index < Steps; index++)
            {
                _ = ScrollSample(fixture.Host.Panel, left, down, ref allocated);
                _ = ScrollSample(fixture.Host.Panel, right, down, ref allocated);
            }

            if (!down)
            {
                continue;
            }

            var name = $"z-{count}.veytest";
            File.WriteAllText(Path.Join(fixture.Data, name), string.Empty);
            File.WriteAllText(Path.Join(fixture.Child, name), string.Empty);
            WaitBrowser(fixture, first, count + ExtraRows + 1);
            WaitBrowser(fixture, second, count + 1);
        }

        trace.Add($"{SampleBrowserResources(process, "open")} ui_bytes={allocated}");
        return (left, right);
    }

    /// <summary>Reads live counts without forcing garbage collection.</summary>
    /// <param name="process">Current process.</param>
    /// <param name="phase">Stage in the cycle.</param>
    /// <returns>Resource counters.</returns>
    private static string SampleBrowserResources(Process process, string phase)
    {
        process.Refresh();
        var gdi = NativeMethods.GetGuiResources(process.Handle, 0);
        var user = NativeMethods.GetGuiResources(process.Handle, 1);
        return $"{phase} private_bytes={process.PrivateMemorySize64} handles={process.HandleCount} gdi={gdi} user={user}";
    }

    /// <summary>Test-only process counters.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Checks the original list handle after disposal.</summary>
        /// <param name="window">Native list handle.</param>
        /// <returns>Nonzero for a live window.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        internal static partial int IsWindow(nint window);

        /// <summary>Reads live Windows object counts for this process.</summary>
        /// <param name="process">Current process handle.</param>
        /// <param name="flags">GDI or USER objects.</param>
        /// <returns>Current count.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        internal static partial uint GetGuiResources(nint process, uint flags);
    }
}
