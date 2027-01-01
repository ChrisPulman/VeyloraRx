// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VeyloraRx.Windows.Tests;

/// <summary>Exercises native file operations only inside isolated temporary directories.</summary>
public sealed class ExplorerFilesTests
{
    /// <summary>Defines the isolated test directory prefix.</summary>
    private const string DirectoryPrefix = "VeyloraRxExplorer-";

    /// <summary>Defines the original copy contents.</summary>
    private const string OriginalBytes = "original bytes";

    /// <summary>Defines the item leaf name.</summary>
    private const string ItemName = "item.txt";

    /// <summary>Defines the expected preserved contents.</summary>
    private const string PreservedBytes = "keep me";

    /// <summary>Defines the created folder name.</summary>
    private const string FolderName = "new folder";

    /// <summary>Defines a path cancellation must never access.</summary>
    private const string UnusedPath = "unused";

    /// <summary>Copies bytes natively while preserving existing destinations on every failed copy.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CopiesWithoutReplacingFiles()
    {
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var source = Path.Combine(root.FullName, "source.txt");
            await File.WriteAllTextAsync(source, OriginalBytes);
            var target = root.CreateSubdirectory("target").FullName;
            ExplorerFiles.Copy(source, target, CancellationToken.None);
            var copy = Path.Combine(target, "source.txt");
            await Assert.That(await File.ReadAllTextAsync(copy)).IsEqualTo(OriginalBytes);
            await File.WriteAllTextAsync(source, "changed bytes");
            await Assert.That(() => ExplorerFiles.Copy(source, target, CancellationToken.None)).Throws<Win32Exception>();
            await Assert.That(await File.ReadAllTextAsync(copy)).IsEqualTo(OriginalBytes);
            await Assert.That(await File.ReadAllTextAsync(source)).IsEqualTo("changed bytes");
            await Assert.That(() => ExplorerFiles.Copy(source, Path.Combine(root.FullName, "missing"), CancellationToken.None)).Throws<Win32Exception>();
            await Assert.That(() => ExplorerFiles.Copy(target, root.FullName, CancellationToken.None)).Throws<Win32Exception>();
            await Assert.That(() => ExplorerFiles.Copy(Path.Combine(root.FullName, "absent.txt"), target, CancellationToken.None)).Throws<FileNotFoundException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Rejects a single offline source before creating any partial copy.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task OfflineRootDoesNotStage()
    {
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var source = Path.Join(root.FullName, ItemName);
            await File.WriteAllTextAsync(source, OriginalBytes);
            var target = root.CreateSubdirectory(FolderName);
            File.SetAttributes(source, FileAttributes.Offline);
            await Assert.That(() => ExplorerFiles.Copy(source, target.FullName, CancellationToken.None)).Throws<NotSupportedException>();
            await Assert.That(target.EnumerateFileSystemInfos()).IsEmpty();
            await Assert.That(File.Exists(source)).IsTrue();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Copies nested, hidden and empty entries while rejecting merges and recursive destinations.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CopiesFolderTree()
    {
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var source = root.CreateSubdirectory(FolderName);
            var child = source.CreateSubdirectory("nested");
            var empty = child.CreateSubdirectory("empty");
            var hidden = Path.Combine(child.FullName, ItemName);
            await File.WriteAllTextAsync(hidden, OriginalBytes);
            File.SetAttributes(hidden, FileAttributes.Hidden);
            var target = root.CreateSubdirectory($"{FolderName}-other").FullName;
            await Assert.That(() => ExplorerFiles.Copy(source.FullName, source.FullName, CancellationToken.None)).Throws<IOException>();
            await Assert.That(() => ExplorerFiles.Copy(source.FullName, child.FullName, CancellationToken.None)).Throws<IOException>();
            await Assert.That(Directory.Exists(Path.Join(child.FullName, FolderName))).IsFalse();
            await Assert.That(() => ExplorerFiles.Copy(source.FullName, Path.Join(root.FullName, UnusedPath), CancellationToken.None)).Throws<Win32Exception>();
            ExplorerFiles.Copy(source.FullName + Path.DirectorySeparatorChar, target, CancellationToken.None);
            var copied = Path.Join(target, FolderName, child.Name);
            await Assert.That(Directory.Exists(Path.Join(copied, empty.Name))).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(Path.Join(copied, ItemName))).IsEqualTo(OriginalBytes);
            await Assert.That(() => ExplorerFiles.Copy(source.FullName, target, CancellationToken.None)).Throws<Win32Exception>();
            await Assert.That(await File.ReadAllTextAsync(hidden)).IsEqualTo(OriginalBytes);
            await Assert.That(() => ExplorerFiles.CheckEntry(FileAttributes.ReparsePoint, hidden)).Throws<NotSupportedException>();
            await Assert.That(() => ExplorerFiles.CheckEntry(FileAttributes.Offline, hidden)).Throws<NotSupportedException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Stops at the supported depth without merging or removing existing entries.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task BoundsTreeDepth()
    {
        const int Depth = 128;
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var source = root.CreateSubdirectory(FolderName);
            var deepest = source;
            for (var level = 0; level < Depth; level++)
            {
                deepest = deepest.CreateSubdirectory("d");
            }

            var target = root.CreateSubdirectory("destination");
            await Assert.That(() => ExplorerFiles.Copy(source.FullName, target.FullName, CancellationToken.None)).Throws<NotSupportedException>();
            await Assert.That(Directory.Exists(Path.Combine(target.FullName, FolderName))).IsFalse();
            var partial = target.GetDirectories(".VeyloraRx-*.partial");
            await Assert.That(partial.Length).IsEqualTo(1);
            await Assert.That(Directory.Exists(Path.Join(partial[0].FullName, "d"))).IsTrue();
            await Assert.That(Directory.Exists(deepest.FullName)).IsTrue();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Cancellation and a competing final name leave staged data and the winner intact.</summary>
    /// <param name="directory">Whether the staged root is a directory.</param>
    /// <returns>Publication checks on synthetic paths.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PublishWithoutReplacement(bool directory)
    {
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var staging = Path.Join(root.FullName, "copy.partial");
            var target = Path.Join(root.FullName, "winner");
            var stagedFile = directory ? Path.Join(Directory.CreateDirectory(staging).FullName, ItemName) : staging;
            await File.WriteAllTextAsync(stagedFile, OriginalBytes);
            await Assert.That(() => ExplorerFiles.PublishCopy(staging, target, new(true))).Throws<OperationCanceledException>();
            await Assert.That(Path.Exists(target)).IsFalse();
            var winner = directory ? Path.Join(Directory.CreateDirectory(target).FullName, ItemName) : target;
            await File.WriteAllTextAsync(winner, PreservedBytes);
            await Assert.That(() => ExplorerFiles.PublishCopy(staging, target, CancellationToken.None)).Throws<Win32Exception>();
            await Assert.That(await File.ReadAllTextAsync(winner)).IsEqualTo(PreservedBytes);
            await Assert.That(await File.ReadAllTextAsync(stagedFile)).IsEqualTo(OriginalBytes);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Moves and renames both native files and nonempty directories without overwriting.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MovesAndRenamesItems()
    {
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var source = Path.Combine(root.FullName, ItemName);
            await File.WriteAllTextAsync(source, PreservedBytes);
            var target = root.CreateSubdirectory("target").FullName;
            ExplorerFiles.Move(source, target, CancellationToken.None);
            var moved = Path.Combine(target, ItemName);
            await Assert.That(File.Exists(source)).IsFalse();
            await Assert.That(await File.ReadAllTextAsync(moved)).IsEqualTo(PreservedBytes);
            ExplorerFiles.Rename(moved, "renamed.txt");
            var renamed = Path.Combine(target, "renamed.txt");
            await Assert.That(File.Exists(moved)).IsFalse();
            await Assert.That(await File.ReadAllTextAsync(renamed)).IsEqualTo(PreservedBytes);
            var directory = root.CreateSubdirectory("folder").FullName;
            await File.WriteAllTextAsync(Path.Combine(directory, "child.txt"), "child");
            ExplorerFiles.Move(directory + Path.DirectorySeparatorChar, target, CancellationToken.None);
            var movedDirectory = Path.Combine(target, "folder");
            await Assert.That(Directory.Exists(directory)).IsFalse();
            ExplorerFiles.Rename(movedDirectory + Path.DirectorySeparatorChar, "renamed-folder");
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(target, "renamed-folder", "child.txt"))).IsEqualTo("child");
            await File.WriteAllTextAsync(source, "preserve source");
            await File.WriteAllTextAsync(moved, "preserve target");
            await Assert.That(() => ExplorerFiles.Move(source, target, CancellationToken.None)).Throws<Win32Exception>();
            await Assert.That(() => ExplorerFiles.Rename(renamed, ItemName)).Throws<Win32Exception>();
            await Assert.That(await File.ReadAllTextAsync(source)).IsEqualTo("preserve source");
            await Assert.That(await File.ReadAllTextAsync(moved)).IsEqualTo("preserve target");
            await Assert.That(await File.ReadAllTextAsync(renamed)).IsEqualTo(PreservedBytes);
            ExplorerFiles.NewFolder(target, FolderName);
            await Assert.That(Directory.Exists(Path.Combine(target, FolderName))).IsTrue();
            await Assert.That(() => ExplorerFiles.NewFolder(target, FolderName)).Throws<Win32Exception>();
            await Assert.That(() => ExplorerFiles.NewFolder(target, ItemName)).Throws<Win32Exception>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Rejects Windows aliases and path syntax before any native mutation.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RejectsInvalidNames()
    {
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            string[] invalid =
            [
                string.Empty, " ", ".", "..", "trailing.", "trailing ", "bad/name", "bad\\name", "bad:name", "bad?name", "\0", "bad\nname",
                "CON", "prn.txt", "aux", "NUL.bin", "conin$", "CONOUT$", "COM1", "COM9", "lpt1.txt", "LPT9", "COM¹", "LPT²", "COM³", "CON .txt",
            ];
            foreach (var name in invalid)
            {
                await Assert.That(() => ExplorerFiles.NewFolder(root.FullName, name)).Throws<ArgumentException>();
                await Assert.That(() => ExplorerFiles.Rename(Path.Combine(root.FullName, "absent.txt"), name)).Throws<ArgumentException>();
            }

            await Assert.That(() => ExplorerFiles.NewFolder(root.FullName, null!)).Throws<ArgumentNullException>();
            var volume = Path.GetPathRoot(root.FullName)!;
            await Assert.That(() => ExplorerFiles.Rename(volume, "renamed-volume")).Throws<ArgumentException>();
            await Assert.That(() => ExplorerFiles.Copy(volume, root.FullName, CancellationToken.None)).Throws<ArgumentException>();
            await Assert.That(() => ExplorerFiles.Move(volume, root.FullName, CancellationToken.None)).Throws<ArgumentException>();
            foreach (var name in new[] { "ordinary", "file.ext", "COM0", "COMa", "COM²x", "LPT0", "PORT", "COM" })
            {
                ExplorerFiles.NewFolder(root.FullName, name);
                await Assert.That(Directory.Exists(Path.Combine(root.FullName, name))).IsTrue();
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Exercises native chunk accounting and ZIP input bytes without a progress pre-scan.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ReportsTransferBytes()
    {
        const int Completed = 2;
        const int Size = (3 * 1024 * 1024) + 127;
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var path = Path.Join(root.FullName, ItemName);
            var bytes = new byte[Size];
            Array.Fill(bytes, (byte)1);
            await File.WriteAllBytesAsync(path, bytes);
            var meter = new TransferMeter(CancellationToken.None);
            ExplorerFiles.CopyTracked(path, root.CreateSubdirectory("copy").FullName, meter);
            meter.CompleteItem();
            await Assert.That(meter.Read()).IsEqualTo((1, (long)Size));
            ExplorerFiles.CreateZipTracked(root.FullName, "archive", [path], meter);
            await Assert.That(meter.Read()).IsEqualTo((Completed, (long)Size + Size));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Preserves an existing staging file and never publishes a conflicting archive.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ZipStagingCollisionPreservesExistingData()
    {
        var root = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var source = Path.Join(root.FullName, ItemName);
            await File.WriteAllTextAsync(source, OriginalBytes);
            var meter = new TransferMeter(CancellationToken.None) { StagingName = ExplorerFiles.NewStagingName() };
            var staging = Path.Join(root.FullName, meter.StagingName!);
            await File.WriteAllTextAsync(staging, PreservedBytes);
            await Assert.That(() => ExplorerFiles.CreateZipTracked(root.FullName, "archive", [source], meter)).Throws<IOException>();
            await Assert.That(await File.ReadAllTextAsync(staging)).IsEqualTo(PreservedBytes);
            await Assert.That(await File.ReadAllTextAsync(source)).IsEqualTo(OriginalBytes);
            await Assert.That(File.Exists(Path.Join(root.FullName, "archive.zip"))).IsFalse();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Honors pre-start cancellation and the unmanaged callback ABI without touching user data.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task HonorsNativeCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        await Assert.That(InvokeProgress(cancellation.Token)).IsEqualTo(0U);
        await cancellation.CancelAsync();
        var token = cancellation.Token;
        await Assert.That(InvokeProgress(token)).IsEqualTo(1U);
        await Assert.That(() => ExplorerFiles.Copy(UnusedPath, UnusedPath, token)).Throws<OperationCanceledException>();
        await Assert.That(() => ExplorerFiles.Move(UnusedPath, UnusedPath, token)).Throws<OperationCanceledException>();
        await Assert.That(() => ExplorerFiles.Complete(0, token)).Throws<OperationCanceledException>();
        await Assert.That(() => ExplorerFiles.CompleteCopy(-1, token)).Throws<OperationCanceledException>();
        ExplorerFiles.Complete(1, token);
        ExplorerFiles.CompleteCopy(0, token);
    }

    /// <summary>Calls the exact native progress signature using a safely rooted token.</summary>
    /// <param name="token">The tested cancellation state.</param>
    /// <returns>The native progress action.</returns>
    private static unsafe uint InvokeProgress(CancellationToken token)
    {
        var state = GCHandle.Alloc(new TransferMeter(token));
        try
        {
            var callback = (delegate* unmanaged[Stdcall]<nint, nint, uint>)&ExplorerFiles.Progress;
            return callback(0, GCHandle.ToIntPtr(state));
        }
        finally
        {
            state.Free();
        }
    }
}
