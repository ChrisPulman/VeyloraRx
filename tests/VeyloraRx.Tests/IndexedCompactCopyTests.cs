// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises drive search in the compact file list.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks clipboard ownership, query retention and destination isolation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompactCopiesIndexedResults()
    {
        var trace = await SessionTrace(CopyCompactIndexedResults);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Searches from a previously writable folder.</summary>
    /// <returns>Observed selection and clipboard checks.</returns>
    private static List<string> CopyCompactIndexedResults()
    {
        using var root = new SessionRoot();
        var volume = Directory.CreateDirectory(Path.Join(root.Path, "volume")).FullName;
        var first = Path.Join(volume, "ReportOne.txt");
        var second = Path.Join(volume, "ReportTwo.txt");
        File.WriteAllText(first, "first");
        File.WriteAllText(second, "second");
        var catalog = new DriveCatalog(Path.Join(root.Path, "cache")) { Roots = () => [volume], Serial = static _ => 1 };
        using var fixture = new FilesFixture(catalog) { ControlDown = true };
        var host = fixture.Host;
        const int ExpectedCopies = 4;
        var writes = fixture.FileWrites;
        fixture.Open();
        host.Navigate(fixture.Data);
        fixture.Wait(InitialFileCount);
        fixture.Model.State.SetQuery("/ReportOne");
        fixture.Wait(1, first);
        _ = CompactKey(fixture, 'C');
        var trace = new List<string> { (writes.Count == 1 && writes[0].Owner == host.Panel && writes[0].Paths.SequenceEqual([first])).ToString() };
        const string Query = "/Report";
        fixture.Model.State.SetQuery(Query);
        _ = CompactKey(fixture, 'C');
        trace.Add((writes.Count == 1).ToString());
        fixture.Wait(InitialFileCount);
        _ = CompactKey(fixture, 'A');
        _ = CompactKey(fixture, 'C');
        _ = CompactKey(fixture, 'X');
        _ = CompactKey(fixture, 'V');
        trace.Add((writes.Count == 2 && ContainsBothHits(writes[^1].Paths, first, second) && fixture.FileReads.Count == 0).ToString());
        fixture.Popup = static (_, _, _, _) => (int)FilePart.Copy;
        _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
        trace.Add((writes.Count == 3 && writes[^1].Paths.SequenceEqual(writes[^InitialFileCount].Paths)).ToString());
        host.FileToolbar(Desktop.FilesButton);
        trace.Add((host.ResultAt(0).Target == "copy-file" && !HasIndexedWrite(fixture)).ToString());
        fixture.Choose(0);
        fixture.Wait(InitialFileCount);
        trace.Add((SendMessage(fixture.List, SelectedFileCount, 0, 0) == InitialFileCount && fixture.Model.State.Query == Query
            && writes.Count == ExpectedCopies && writes[^1].Paths.SequenceEqual(writes[^InitialFileCount].Paths)).ToString());
        fixture.ShiftDown = true;
        _ = CompactKey(fixture, 'A');
        fixture.ShiftDown = false;
        _ = CompactKey(fixture, 'C');
        host.FileToolbar(Desktop.FilesButton);
        trace.Add(((writes.Count, host.ResultAt(0).Target == "copy-file", HasIndexedWrite(fixture)) == (ExpectedCopies, false, false)).ToString());
        fixture.StopIndex();
        return trace;
    }

    /// <summary>Checks both distinct search hits in either index order.</summary>
    /// <param name="paths">Clipboard snapshot.</param>
    /// <param name="first">First expected path.</param>
    /// <param name="second">Second expected path.</param>
    /// <returns>Whether the batch matches exactly.</returns>
    private static bool ContainsBothHits(string[] paths, string first, string second) =>
        paths.Length == InitialFileCount && paths.Contains(first) && paths.Contains(second);

    /// <summary>Checks for actions targeting a stale folder.</summary>
    /// <param name="fixture">Compact window under test.</param>
    /// <returns>Whether a destination command was offered.</returns>
    private static bool HasIndexedWrite(FilesFixture fixture)
    {
        for (var i = 0; i < fixture.Count; i++)
        {
            if (fixture.Host.ResultAt(i).Target is "cut" or "paste" or "new" or "rename" or "zip")
            {
                return true;
            }
        }

        return false;
    }
}
