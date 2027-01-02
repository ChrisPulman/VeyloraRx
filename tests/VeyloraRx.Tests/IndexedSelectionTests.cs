// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks full path identity when the shared drive index publishes a new ranking.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Protects the selected file when another folder contains a matching leaf name.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ReconcileIndexedRows()
    {
        const string Query = "Report";
        const string Name = "Report.txt";
        const string Verb = "file";
        const int Last = 2;
        var first = new Tile(Name, Verb, @"C:\one\Report.txt");
        var second = new Tile(Name, Verb, @"C:\two\Report.txt");
        var third = new Tile(Name, Verb, @"D:\one\Report.txt");
        var previous = new FolderView(Query, first, second, third) { IndexQuery = Query };
        var current = new FolderView("Updated", second, first) { IndexQuery = Query };
        var changed = new FolderView(Query, first) { IndexQuery = Name };
        var keys = new HashSet<(string, bool)>();
        await Assert.That(current.IsRefreshOf(previous, false)).IsTrue();
        await Assert.That(current.IsRefreshOf(previous, true)).IsFalse();
        await Assert.That(changed.IsRefreshOf(previous, false)).IsFalse();
        await Assert.That(current.IsRefreshOf(new("Locations", first), false)).IsFalse();
        await Assert.That(new FolderView("Menu").IsRefreshOf(current, false)).IsFalse();
        await Assert.That(current.ScrollAnchor(previous, 1, keys)).IsEqualTo(0);
        int[] batch = [0, Last];
        await Assert.That(current.Remap(previous, batch, batch.Length, keys)).IsEqualTo(1);
        await Assert.That(batch[0]).IsEqualTo(1);
        await Assert.That(current.Remap(previous, [Last], 1, keys)).IsEqualTo(0);
        await Assert.That(keys.Count).IsEqualTo(0);
        batch[0] = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var retained = current.Remap(previous, batch, batch.Length, keys);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(retained).IsEqualTo(1);
        await Assert.That(allocated).IsEqualTo(0L);
    }
}
