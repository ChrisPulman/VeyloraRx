// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises compact file filters on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Applies and clears an attribute while preserving a folder search.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactFolderAttributeFilter()
    {
        var trace = await SessionTrace(TraceCompactFolderFilter);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Applies and clears an attribute while preserving a drive search.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CompactIndexedAttributeFilter()
    {
        var trace = await SessionTrace(TraceCompactIndexedFilter);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Invokes the compact menu against a real temporary folder.</summary>
    /// <returns>Menu states, query values and visible paths.</returns>
    private static List<string> TraceCompactFolderFilter()
    {
        const int Archive = Desktop.FilterStart + 5;
        using var fixture = new FilesFixture();
        File.SetAttributes(fixture.File, FileAttributes.Archive);
        fixture.Open();
        fixture.Host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        var revision = fixture.Revision;
        fixture.Model.State.SetQuery("Alpha");
        WaitCompactFilter(fixture, revision, 1);
        revision = fixture.Revision;
        var trace = new List<string> { ShowCompactFilter(fixture, Archive, false, false).ToString() };
        WaitCompactFilter(fixture, revision, 1);
        trace.Add((fixture.Model.State.Query == "Alpha attr:archive").ToString());
        trace.Add((fixture.Host.ResultAt(0).Target == fixture.File).ToString());
        revision = fixture.Revision;
        trace.Add(ShowCompactFilter(fixture, Archive, true, false).ToString());
        WaitCompactFilter(fixture, revision, 1);
        trace.Add((fixture.Model.State.Query == "Alpha").ToString());
        revision = fixture.Revision;
        trace.Add(ShowCompactFilter(fixture, Desktop.FilterStart, false, false).ToString());
        WaitCompactFilter(fixture, revision, InitialFileCount);
        trace.Add((fixture.Model.State.Query.Length == 0 && fixture.Host.ResultAt(1).Target == fixture.File).ToString());
        return trace;
    }

    /// <summary>Invokes the same menu while the shared cache supplies drive results.</summary>
    /// <returns>Menu states, query values and visible paths.</returns>
    private static List<string> TraceCompactIndexedFilter()
    {
        const int Archive = Desktop.FilterStart + 5;
        using var root = new SessionRoot();
        var volume = Directory.CreateDirectory(Path.Join(root.Path, "volume")).FullName;
        var first = Path.Join(volume, "ReportOne.txt");
        var second = Path.Join(volume, "ReportTwo.txt");
        File.WriteAllText(first, "first");
        File.WriteAllText(second, "second");
        File.SetAttributes(first, FileAttributes.Archive);
        File.SetAttributes(second, FileAttributes.Normal);
        var catalog = new DriveCatalog(Path.Join(root.Path, "cache")) { Roots = () => [volume], Serial = static _ => 1 };
        using var fixture = new FilesFixture(catalog);
        fixture.Open();
        fixture.Host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        var revision = fixture.Revision;
        fixture.Model.State.SetQuery("/Report");
        WaitCompactFilter(fixture, revision, InitialFileCount);
        revision = fixture.Revision;
        var trace = new List<string> { ShowCompactFilter(fixture, Archive, false, false).ToString() };
        WaitCompactFilter(fixture, revision, 1);
        trace.Add((fixture.Model.State.Query == "/Report attr:archive").ToString());
        trace.Add((fixture.Host.ResultAt(0).Target == first).ToString());
        revision = fixture.Revision;
        trace.Add(ShowCompactFilter(fixture, Archive, true, false).ToString());
        WaitCompactFilter(fixture, revision, InitialFileCount);
        trace.Add((fixture.Model.State.Query == "/Report").ToString());
        revision = fixture.Revision;
        trace.Add(ShowCompactFilter(fixture, Desktop.FilterStart, false, false).ToString());
        WaitCompactFilter(fixture, revision, InitialFileCount);
        trace.Add((fixture.Model.State.Query.Length == 0).ToString());
        trace.Add((fixture.Host.ResultAt(1).Target == fixture.File).ToString());
        fixture.StopIndex();
        return trace;
    }

    /// <summary>Observes the current checked choices and selects a menu command.</summary>
    /// <param name="fixture">The isolated compact file host.</param>
    /// <param name="command">The requested filter command.</param>
    /// <param name="archive">Expected archive check state.</param>
    /// <param name="clear">Expected clear-search check state.</param>
    /// <returns>Whether both observed states matched.</returns>
    private static bool ShowCompactFilter(FilesFixture fixture, int command, bool archive, bool clear)
    {
        const int Archive = Desktop.FilterStart + 5;
        var matched = false;
        fixture.Popup = (menu, _, _, _) =>
        {
            matched = Checked(menu, Archive) == archive && Checked(menu, Desktop.FilterStart) == clear;
            return command;
        };
        _ = SendMessage(fixture.Host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
        return matched;
    }

    /// <summary>Waits for the next published list generation even when the row count stays constant.</summary>
    /// <param name="fixture">The isolated compact file host.</param>
    /// <param name="previous">The previously published generation.</param>
    /// <param name="count">The expected row count.</param>
    /// <exception cref="TimeoutException">The worker did not publish the requested list in time.</exception>
    private static void WaitCompactFilter(FilesFixture fixture, long previous, int count)
    {
        const int TimeoutSeconds = 5;
        if (!SpinWait.SpinUntil(
            () =>
            {
                if (fixture.Revision <= previous)
                {
                    return false;
                }

                fixture.Host.Drain();
                return fixture.Count == count;
            },
            TimeSpan.FromSeconds(TimeoutSeconds)))
        {
            throw new TimeoutException("The filtered compact list did not publish its expected rows.");
        }
    }
}
