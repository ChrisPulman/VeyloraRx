// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security;

namespace VeyloraRx.Search.Tests;

/// <summary>Exercises metadata-only drive discovery and cancellable temporary-directory traversal.</summary>
public sealed class DriveScanTests
{
    /// <summary>A synthetic available root used only by drive discovery test seams.</summary>
    private const string HealthyRoot = "healthy";

    /// <summary>The fixture file used for nested enumeration checks.</summary>
    private const string NestedFile = "file.txt";

    /// <summary>The number of drive types eligible for readiness probing.</summary>
    private const int EligibleTypeCount = 3;

    /// <summary>Includes only ready fixed, removable, and network volumes.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RootsFiltersVolumeTypesAndReadiness()
    {
        var probes = 0;
        var volumes = new List<DriveScanVolume>();
        foreach (var type in Enum.GetValues<DriveType>())
        {
            volumes.Add(new(
                () => type.ToString(),
                () => type,
                () =>
                {
                    probes++;
                    return true;
                }));
        }

        volumes.Add(new(static () => "not-ready", static () => DriveType.Network, static () => false));
        var roots = DriveScan.Roots(() => volumes);
        await Assert.That(roots.Matches(["Removable", "Fixed", "Network"])).IsTrue();
        await Assert.That(probes).IsEqualTo(EligibleTypeCount);
    }

    /// <summary>Isolates every operating-system probe while retaining connected roots.</summary>
    /// <param name="kind">The expected access or operating-system failure.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task RootsRetainsHealthyVolumesAfterProbeFailures(int kind)
    {
        var roots = DriveScan.Roots(() =>
        [
            new(static () => "bad-type", () => throw Failure(kind), static () => true),
            new(static () => "bad-ready", static () => DriveType.Network, () => throw Failure(kind)),
            new(() => throw Failure(kind), static () => DriveType.Fixed, static () => true),
            new(static () => HealthyRoot, static () => DriveType.Fixed, static () => true),
        ]);
        await Assert.That(roots.Matches([HealthyRoot])).IsTrue();
        await Assert.That(DriveScan.Roots(() => throw Failure(kind)).Length).IsEqualTo(0);
    }

    /// <summary>Keeps a previously discovered root if volume enumeration fails.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RootsPreservesPartialEnumeration()
    {
        await Assert.That(DriveScan.Roots(PartialVolumes).Matches([HealthyRoot])).IsTrue();
        await Assert.That(static () => DriveScan.Roots(static () => throw new InvalidOperationException())).Throws<InvalidOperationException>();
        await Assert.That(static () => DriveScan.Roots(static () => [new(static () => "bad", static () => throw new InvalidOperationException(), static () => true)]))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Discovers roots on a worker without scanning their contents.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RootsReturnsFullyQualifiedOperatingSystemRoots()
    {
        var roots = await Task.Run(DriveScan.Roots);
        await Assert.That(Array.TrueForAll(roots, Path.IsPathFullyQualified)).IsTrue();
    }

    /// <summary>Streams fully qualified files recursively while skipping hidden and system metadata.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FilesEnumeratesOnlyVisibleFiles()
    {
        using var fixture = new DriveScanFixture();
        var top = fixture.File("top.txt");
        var child = fixture.File(Path.Combine("nested", "child.txt"));
        _ = fixture.File("hidden.txt", FileAttributes.Hidden);
        _ = fixture.File("system.txt", FileAttributes.System);
        _ = fixture.File(Path.Combine("hidden-dir", "inside.txt"));
        _ = fixture.File(Path.Combine("system-dir", "inside.txt"));
        System.IO.File.SetAttributes(Path.Combine(fixture.Root, "hidden-dir"), FileAttributes.Hidden | FileAttributes.Directory);
        System.IO.File.SetAttributes(Path.Combine(fixture.Root, "system-dir"), FileAttributes.System | FileAttributes.Directory);
        var files = DriveScan.Files(fixture.Root, CancellationToken.None).Sorted();
        await Assert.That(files.Matches(new[] { top, child }.Sorted())).IsTrue();
        await Assert.That(Array.TrueForAll(files, Path.IsPathFullyQualified)).IsTrue();
        await Assert.That(DriveScan.Files(Path.Combine(fixture.Root, "missing"), CancellationToken.None).HasEntry()).IsFalse();
        await Assert.That(DriveScan.Files(top, CancellationToken.None).HasEntry()).IsFalse();
    }

    /// <summary>Does not follow directory junctions, including a cycle back to its own root.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FilesSkipsDirectoryLinks()
    {
        using var fixture = new DriveScanFixture();
        var expected = fixture.File("only.txt");
        var link = Path.Combine(fixture.Root, "cycle");
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
            ArgumentList = { "/d", "/c", "mklink", "/J", link, fixture.Root },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        await process.WaitForExitAsync();
        await Assert.That(Directory.Exists(link)).IsTrue();
        await Assert.That(DriveScan.Files(fixture.Root, CancellationToken.None).Matches([expected])).IsTrue();
        await Assert.That(DriveScan.Files(link, CancellationToken.None).HasEntry()).IsFalse();
        Directory.Delete(link);
    }

    /// <summary>Rejects roots marked as offline, recall placeholders, or links.</summary>
    /// <param name="attributes">The metadata that prevents traversal.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(FileAttributes.ReparsePoint)]
    [Arguments(FileAttributes.Offline)]
    [Arguments((FileAttributes)0x40000)]
    [Arguments((FileAttributes)0x400000)]
    public async Task FilesSkipsUnavailableRootMetadata(FileAttributes attributes)
    {
        using var fixture = new DriveScanFixture();
        var result = DriveScan.Files(
            fixture.Root,
            static _ => throw new InvalidOperationException("A skipped root must not be opened."),
            _ => attributes | FileAttributes.Directory,
            CancellationToken.None);
        await Assert.That(result.HasEntry()).IsFalse();
    }

    /// <summary>Allows explicitly selected volume roots whose metadata includes hidden or system flags.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FilesAllowsExplicitHiddenSystemRoot()
    {
        using var fixture = new DriveScanFixture();
        var expected = fixture.File("visible.txt");
        var result = DriveScan.Files(
            fixture.Root,
            _ => new DriveScanEnumerator([new(expected, false)]),
            static _ => FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System,
            CancellationToken.None);
        await Assert.That(result.Matches([expected])).IsTrue();
    }

    /// <summary>Skips root-access and directory-opening errors without leaking directory handles.</summary>
    /// <param name="kind">The expected access or operating-system failure.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task FilesSkipsAccessFailures(int kind)
    {
        using var fixture = new DriveScanFixture();
        await Assert.That(DriveScan.Files(
            fixture.Root,
            _ => throw Failure(kind),
            static _ => FileAttributes.Directory,
            CancellationToken.None).HasEntry()).IsFalse();
        await Assert.That(DriveScan.Files(
            fixture.Root,
            static _ => throw new InvalidOperationException(),
            _ => throw Failure(kind),
            CancellationToken.None).HasEntry()).IsFalse();
        using var enumerator = new DriveScanEnumerator([], Failure(kind));
        await Assert.That(DriveScan.Files(
            fixture.Root,
            _ => enumerator,
            static _ => FileAttributes.Directory,
            CancellationToken.None).HasEntry()).IsFalse();
        await Assert.That(enumerator.Disposed).IsTrue();
    }

    /// <summary>Propagates programming errors from each injectable boundary and disposes active enumerators.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FilesPropagatesUnexpectedFailures()
    {
        using var fixture = new DriveScanFixture();
        await Assert.That(() => DriveScan.Files(
            fixture.Root,
            static _ => throw new InvalidOperationException(),
            static _ => FileAttributes.Directory,
            CancellationToken.None).Collect()).Throws<InvalidOperationException>();
        await Assert.That(() => DriveScan.Files(
            fixture.Root,
            static _ => throw new InvalidOperationException(),
            static _ => throw new InvalidOperationException(),
            CancellationToken.None).Collect()).Throws<InvalidOperationException>();
        using var enumerator = new DriveScanEnumerator([], new InvalidOperationException());
        await Assert.That(() => DriveScan.Files(
            fixture.Root,
            _ => enumerator,
            static _ => FileAttributes.Directory,
            CancellationToken.None).Collect()).Throws<InvalidOperationException>();
        await Assert.That(enumerator.Disposed).IsTrue();
    }

    /// <summary>Stops an obsolete directory-only subtree without skipping a similarly named sibling.</summary>
    /// <param name="afterOpen">Whether the invalidation occurs after opening the directory.</param>
    /// <returns>Traversal and handle lifetime assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PrunesChangedBranches(bool afterOpen)
    {
        using var fixture = new DriveScanFixture();
        var stale = Path.Combine(fixture.Root, "old");
        var sibling = Path.Combine(fixture.Root, "older");
        var expected = Path.Combine(sibling, NestedFile);
        using var outer = new DriveScanEnumerator([new(stale, true), new(sibling, true)]);
        using var obsolete = new DriveScanEnumerator([new(Path.Combine(stale, "empty"), true)]);
        using var healthy = new DriveScanEnumerator([new(expected, false)]);
        var opened = false;
        IEnumerator<DriveScanEntry> Open(string path)
        {
            if (path == stale)
            {
                opened = true;
                return obsolete;
            }

            if (path == fixture.Root)
            {
                return outer;
            }

            return path == sibling ? healthy : throw new InvalidOperationException(path);
        }

        var files = DriveScan.Files(
            fixture.Root,
            Open,
            static _ => FileAttributes.Directory,
            CancellationToken.None,
            path => path == stale && (!afterOpen || opened));
        await Assert.That(files.Matches([expected])).IsTrue();
        await Assert.That(opened).IsEqualTo(afterOpen);
        await Assert.That(obsolete.Disposed).IsEqualTo(afterOpen);
        await Assert.That(outer.Disposed).IsTrue();
        await Assert.That(healthy.Disposed).IsTrue();
    }

    /// <summary>Stops before root access if already cancelled and releases every active depth on later cancellation.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FilesCancelsAndDisposesEveryDirectory()
    {
        using var fixture = new DriveScanFixture();
        using var cancellation = new CancellationTokenSource();
        var nested = Path.Combine(fixture.Root, "child");
        using var outer = new DriveScanEnumerator([new(nested, true)]);
        using var inner = new DriveScanEnumerator([new(Path.Combine(nested, NestedFile), false)]);
        using var files = DriveScan.Files(
            fixture.Root,
            path => path == fixture.Root ? outer : inner,
            static _ => FileAttributes.Directory,
            cancellation.Token).GetEnumerator();
        await Assert.That(files.MoveNext()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(() => files.MoveNext()).Throws<OperationCanceledException>();
        await Assert.That(outer.Disposed).IsTrue();
        await Assert.That(inner.Disposed).IsTrue();
        await Assert.That(() => DriveScan.Files(fixture.Root, cancellation.Token).Collect()).Throws<OperationCanceledException>();
    }

    /// <summary>Disposes parent and child directory handles when a consumer stops after its first result.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FilesDisposesAfterEarlyConsumerExit()
    {
        using var fixture = new DriveScanFixture();
        var nested = Path.Combine(fixture.Root, "child");
        using var outer = new DriveScanEnumerator([new(nested, true)]);
        using var inner = new DriveScanEnumerator([new(Path.Combine(nested, NestedFile), false)]);
        var first = DriveScan.Files(
            fixture.Root,
            path => path == fixture.Root ? outer : inner,
            static _ => FileAttributes.Directory,
            CancellationToken.None).FirstEntry();
        await Assert.That(first).IsEqualTo(Path.Combine(nested, NestedFile));
        await Assert.That(outer.Disposed).IsTrue();
        await Assert.That(inner.Disposed).IsTrue();
    }

    /// <summary>Creates one expected operating-system failure.</summary>
    /// <param name="kind">The failure selector.</param>
    /// <returns>The selected exception.</returns>
    private static Exception Failure(int kind) => kind switch
    {
        0 => new IOException(),
        1 => new UnauthorizedAccessException(),
        _ => new SecurityException(),
    };

    /// <summary>Simulates a drive-list refresh interrupted after a healthy drive.</summary>
    /// <returns>The partially available drive list.</returns>
    /// <exception cref="IOException">Always thrown after yielding the healthy root.</exception>
    private static IEnumerable<DriveScanVolume> PartialVolumes()
    {
        yield return new(static () => HealthyRoot, static () => DriveType.Fixed, static () => true);
        throw new IOException();
    }
}
