// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises packaged launch handoff and package identity grouping.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Confirms packaged targets reach only the injected launcher and match corresponding windows.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ActivatesPackages()
    {
        var trace = await SessionTrace(ExercisePackage);
        await Assert.That(trace).IsEqualTo("True|Tools|True|True");
    }

    /// <summary>Proves the default inventory uses Windows and preserves cancellation.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CatalogFailureLeavesSearchAvailable()
    {
        var read = new SessionOptions().Index.InstalledApplications!;
        var apps = read(CancellationToken.None);
        await Assert.That(apps.Count).IsGreaterThan(0);
        await Assert.That(PackageCatalog.IsTarget(apps[0].Target)).IsTrue();
        var unavailable = InstalledApplications.Discover(static (_, _) => throw new UnauthorizedAccessException(), CancellationToken.None);
        await Assert.That(unavailable.Count).IsEqualTo(0);
        await Assert.That(() => read(new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Drives private dock buttons with an injected Windows handoff.</summary>
    /// <returns>Launch and window identity observations.</returns>
    private static List<string> ExercisePackage()
    {
        const uint FirstTask = 300;
        const string App = "Maker.Tools_0123456789abc!Window";
        const string Pin = PackageCatalog.Prefix + App;
        using var fixture = new RoutingFixture();
        var model = fixture.Model;
        model.Save(model.Settings with { Pins = [Pin, $"{Pin} /args"] });
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        _ = SendMessage(dock, CommandMessage, FirstTask, 0);
        _ = SendMessage(dock, CommandMessage, FirstTask + 1, 0);
        const int Handle = 10;
        var projection = new DockProjection();
        const int Slots = 2;
        projection.Start(Slots, [Pin]);
        projection.Add(new(Handle, 1, "Unrelated", "Other", string.Empty, false, false));
        var vacant = projection[0].Task is null;
        projection.Add(new(Handle, 1, "Active", App, string.Empty, false, false));
        return
        [
            (fixture.Launches is [Pin]).ToString(),
            InstalledApplications.Caption(Pin),
            vacant.ToString(),
            (projection[0].Count == 1).ToString(),
        ];
    }
}
