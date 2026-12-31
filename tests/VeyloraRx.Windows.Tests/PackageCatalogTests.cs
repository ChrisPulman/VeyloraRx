// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies application identity validation and non-activating icon lookup.</summary>
public sealed partial class ApplicationIconTests
{
    /// <summary>Rejects non-package targets, ambiguous names and path or command syntax.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RejectsForeignTargets()
    {
        const string Family = "Maker.Tools_0123456789abc!";
        const int Oversized = 131;
        await Assert.That(PackageCatalog.IsTarget($"{PackageCatalog.Prefix}{Family}App")).IsTrue();
        await Assert.That(PackageCatalog.IsTarget($"{Family}App")).IsFalse();
        string[] invalid =
        [
            string.Empty, new('x', Oversized), "short!App", Family, "Maker-0123456789abc!Tool",
            @"Maker\Bad_0123456789abc!App", "Maker_0123456789ab?!App", $"{Family}App!More",
            $"{Family}App /switch", $"{Family}App\0more", $"{Family}../other", $"{Family}C:",
        ];
        foreach (var identity in invalid)
        {
            await Assert.That(PackageCatalog.IsTarget(PackageCatalog.Prefix + identity)).IsFalse();
        }
    }

    /// <summary>Uses the current Windows AppsFolder without starting applications or mutating registrations.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ReadsPublishedIcons()
    {
        var items = new List<string>();
        PackageCatalog.Read((_, target) => items.Add(target), CancellationToken.None, 1);
        await Assert.That(items.Count).IsLessThanOrEqualTo(1);
        items.Clear();
        PackageCatalog.Read((_, target) => items.Add(target), CancellationToken.None);
        var source = new ApplicationIconSource();
        var found = false;
        foreach (var item in items)
        {
            using var small = source.Load(null, item, SmallPixels);
            using var large = source.Load(null, item, LargePixels);
            if (small is null || large is null)
            {
                continue;
            }

            found = true;
            break;
        }

        await Assert.That(found).IsTrue();
        using var missing = source.Load(null, $"{PackageCatalog.Prefix}VeyloraRx.Absent_0000000000000!Test", SmallPixels);
        await Assert.That(missing).IsNull();
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        await Assert.That(() => PackageCatalog.Read((_, _) => cancellation.Cancel(), token)).Throws<OperationCanceledException>();
    }
}
