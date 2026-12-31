// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using VeyloraRx.Shelf;

namespace VeyloraRx.Shelf.Tests;

/// <summary>Tests file reference management and persistence.</summary>
public class FileShelfTests
{
    /// <summary>The persistence file name.</summary>
    private const string StorageName = "shelf.dat";

    /// <summary>The target name.</summary>
    private const string TargetName = "target";

    /// <summary>Commits Unicode references in order with the original line format.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task BatchPreservesFormatAndOrder()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var storage = Path.Combine(root.FullName, StorageName);
            var first = Path.Combine(root.FullName, "Résumé 📄.txt");
            var second = Path.Combine(root.FullName, "東京");
            var third = Path.Combine(root.FullName, TargetName);
            var shelf = new FileShelf(storage);
            var view = shelf.Items;
            await Assert.That(shelf.AddRange([])).IsEqualTo(0);
            await Assert.That(shelf.AddRange([first])).IsEqualTo(1);
            await Assert.That(shelf.AddRange([first])).IsEqualTo(0);
            string[] batch = [first.ToUpperInvariant(), second, third, third.ToUpperInvariant()];
            const int NewReferences = 2;
            await Assert.That(shelf.AddRange(batch)).IsEqualTo(NewReferences);
            await Assert.That(shelf.AddRange(batch)).IsEqualTo(0);
            string[] expected = [first, second, third];
            await Assert.That(string.Join('|', view)).IsEqualTo(string.Join('|', expected));
            var originalFormat = new StringBuilder();
            foreach (var path in expected)
            {
                _ = originalFormat.AppendLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(path)));
            }

            var bytes = await File.ReadAllBytesAsync(storage);
            await Assert.That(bytes.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(originalFormat.ToString()))).IsTrue();
            await Assert.That(string.Join('|', new FileShelf(storage).Items)).IsEqualTo(string.Join('|', expected));
            await Assert.That(new FileShelf().AddRange(batch)).IsEqualTo(expected.Length);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Rejects the entire drop when a late path or the final replacement fails.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task BatchFailureKeepsPreviousSnapshot()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var storage = Path.Combine(root.FullName, StorageName);
            var shelf = new FileShelf(storage);
            await Assert.That(shelf.Add(root.FullName)).IsTrue();
            var original = await File.ReadAllBytesAsync(storage);
            var first = Path.Combine(root.FullName, "first");
            var last = Path.Combine(root.FullName, "last");
            await Assert.That(() => shelf.AddRange([first, "\0"])).Throws<ArgumentException>();
            await using (File.OpenRead(storage))
            {
                await Assert.That(() => shelf.AddRange([first, last])).Throws<UnauthorizedAccessException>();
            }

            await Assert.That(shelf.Items.Count).IsEqualTo(1);
            var preserved = await File.ReadAllBytesAsync(storage);
            await Assert.That(preserved.AsSpan().SequenceEqual(original)).IsTrue();
            await Assert.That(root.GetFiles().Length).IsEqualTo(1);
            await Assert.That(shelf.AddRange([first, last])).IsEqualTo(new[] { first, last }.Length);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Invalid storage is preserved and cannot be overwritten by shelf operations.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task InvalidStorageIsPreserved()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            var storage = Path.Combine(root, StorageName);
            var valid = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.Combine(root, TargetName)));
            string[] invalidLines = ["%%%", string.Empty, Convert.ToBase64String([0xff]),
                Convert.ToBase64String("relative"u8), Convert.ToBase64String("C:\\bad\0name"u8)];
            foreach (var invalid in invalidLines)
            {
                var original = valid + Environment.NewLine + invalid + Environment.NewLine;
                await File.WriteAllTextAsync(storage, original);
                var shelf = new FileShelf(storage);
                await Assert.That(shelf.HasInvalidStorage).IsTrue();
                await Assert.That(shelf.Items.Count).IsEqualTo(0);
                await Assert.That(() => shelf.Add(Path.Combine(root, "new"))).Throws<InvalidOperationException>();
                await Assert.That(() => shelf.Clear()).Throws<InvalidOperationException>();
                await Assert.That(await File.ReadAllTextAsync(storage)).IsEqualTo(original);
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Bounds bytes and record count without modifying rejected data.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task OversizeStorageIsPreserved()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            var storage = Path.Combine(root, StorageName);
            var oversized = new string('A', FileShelf.MaximumStorageBytes + 1);
            await File.WriteAllTextAsync(storage, oversized);
            var shelf = new FileShelf(storage);
            await Assert.That(shelf.HasInvalidStorage).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(storage)).IsEqualTo(oversized);

            var line = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.Combine(root, TargetName)));
            await File.WriteAllLinesAsync(storage, Enumerable.Repeat(line, FileShelf.MaximumItems + 1));
            shelf = new(storage);
            await Assert.That(shelf.HasInvalidStorage).IsTrue();
            await Assert.That(shelf.Items.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Rejects additions beyond the record limit without changing the shelf.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task AdditionBeyondLimitIsRejected()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            var storage = Path.Combine(root, StorageName);
            var lines = new string[FileShelf.MaximumItems];
            for (var index = 0; index < lines.Length; index++)
            {
                lines[index] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.Combine(root, index.ToString())));
            }

            await File.WriteAllLinesAsync(storage, lines);
            var shelf = new FileShelf(storage);
            await Assert.That(shelf.HasInvalidStorage).IsFalse();
            await Assert.That(shelf.Items.Count).IsEqualTo(FileShelf.MaximumItems);
            await Assert.That(() => shelf.AddRange([root, storage])).Throws<InvalidOperationException>();
            await Assert.That(() => shelf.Add(Path.Combine(root, "extra"))).Throws<InvalidOperationException>();
            await Assert.That(new FileShelf(storage).Items.Count).IsEqualTo(FileShelf.MaximumItems);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Rejects a candidate that exceeds the byte limit before writing it.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task AdditionBeyondByteLimitIsRejected()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            const int remainingBytes = 12_000;
            const int ordinaryLength = 180;
            const int longLength = 20_000;
            var storage = Path.Combine(root, StorageName);
            var lines = new List<string>();
            var size = 0;
            while (size < FileShelf.MaximumStorageBytes - remainingBytes)
            {
                var path = Path.Combine(root, new string('a', ordinaryLength) + lines.Count);
                var line = Convert.ToBase64String(Encoding.UTF8.GetBytes(path));
                lines.Add(line);
                size += line.Length + Environment.NewLine.Length;
            }

            await File.WriteAllLinesAsync(storage, lines);
            var original = await File.ReadAllTextAsync(storage);
            var shelf = new FileShelf(storage);
            await Assert.That(shelf.HasInvalidStorage).IsFalse();
            await Assert.That(() => shelf.Add(Path.Combine(root, new('b', longLength)))).Throws<InvalidOperationException>();
            await Assert.That(await File.ReadAllTextAsync(storage)).IsEqualTo(original);
            await Assert.That(shelf.Items.Count).IsEqualTo(lines.Count);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Checks ordered additions, deduplication, removal and clearing.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task InMemoryShelfMaintainsReferences()
    {
        var shelf = new FileShelf();
        var first = Path.GetFullPath("shelf-file.txt");
        var second = Path.GetFullPath("shelf-folder");

        await Assert.That(shelf.Add(first)).IsTrue();
        await Assert.That(shelf.Add(Path.Combine(Path.GetDirectoryName(first)!, ".", Path.GetFileName(first)))).IsFalse();
        await Assert.That(shelf.Add(second)).IsTrue();
        await Assert.That(shelf.Items.Count).IsEqualTo(new[] { first, second }.Length);
        await Assert.That(shelf.Items[0]).IsEqualTo(first);
        await Assert.That(shelf.Items[1]).IsEqualTo(second);
        await Assert.That(shelf.Remove(first)).IsTrue();
        await Assert.That(shelf.Remove(first)).IsFalse();
        await Assert.That(shelf.Items[0]).IsEqualTo(second);
        shelf.Clear();
        await Assert.That(shelf.Items.Count).IsEqualTo(0);
    }

    /// <summary>Checks persisted changes and preservation of targets.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ChangesRoundTripWithoutDeletingTargets()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            var storage = Path.Combine(root, "nested", StorageName);
            var file = Path.Combine(root, "file.txt");
            var folder = Path.Combine(root, "folder");
            await File.WriteAllTextAsync(file, "content");
            _ = Directory.CreateDirectory(folder);
            var shelf = new FileShelf(storage);
            await Assert.That(shelf.Add(file)).IsTrue();
            await Assert.That(shelf.Add(folder)).IsTrue();
            var loaded = new FileShelf(storage);
            await Assert.That(loaded.Items.Count).IsEqualTo(new[] { file, folder }.Length);
            await Assert.That(loaded.Items[0]).IsEqualTo(file);
            await Assert.That(loaded.Remove(file)).IsTrue();
            await Assert.That(File.Exists(file)).IsTrue();
            await Assert.That(new FileShelf(storage).Items.Count).IsEqualTo(1);
            loaded.Clear();
            await Assert.That(Directory.Exists(folder)).IsTrue();
            await Assert.That(new FileShelf(storage).Items.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Checks duplicate entries loaded from storage.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task LoadedDuplicatesAreIgnored()
    {
        var storage = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var item = Path.GetFullPath("missing.txt");
            var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(item));
            File.WriteAllLines(storage, [encoded, encoded]);
            var shelf = new FileShelf(storage);
            await Assert.That(shelf.Items.Count).IsEqualTo(1);
            await Assert.That(shelf.Items[0]).IsEqualTo(item);
        }
        finally
        {
            File.Delete(storage);
        }
    }

    /// <summary>Loads a network reference without querying its target.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task NetworkReferencesArePreserved()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            var storage = Path.Combine(root, StorageName);
            var networkPath = Path.Combine(@"\\invalid.invalid\share", "folder");
            var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(networkPath));
            await File.WriteAllLinesAsync(storage, [encoded]);
            var shelf = new FileShelf(storage);
            await Assert.That(shelf.HasInvalidStorage).IsFalse();
            await Assert.That(shelf.Items.Count).IsEqualTo(1);
            await Assert.That(shelf.Items[0]).IsEqualTo(networkPath);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Checks failed writes do not change memory or leave temporary files.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task FailedPersistenceDoesNotChangeShelf()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            var shelf = new FileShelf(root);
            var failed = false;
            try
            {
                _ = shelf.Add(Path.Combine(root, TargetName));
            }
            catch (IOException)
            {
                failed = true;
            }
            catch (UnauthorizedAccessException)
            {
                failed = true;
            }

            await Assert.That(failed).IsTrue();
            await Assert.That(shelf.Items.Count).IsEqualTo(0);
            await Assert.That(Directory.GetFiles(Path.GetDirectoryName(root)!, $"{Path.GetFileName(root)}.*.tmp").Length).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
