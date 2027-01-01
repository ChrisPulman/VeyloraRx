// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Exercises real shell link persistence without activating the target.</summary>
public sealed class ShortcutCreationTests
{
    /// <summary>Verifies shell link metadata, a collision, cancellation and missing targets.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CreatesNativeReference()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var source = Path.Join(root.FullName, "test app.exe");
            var link = $"{source} - Shortcut.lnk";
            await File.WriteAllTextAsync(source, "fixture");
            await Assert.That(() => ExplorerFiles.CreateShortcut(source, new(true))).Throws<OperationCanceledException>();
            await Assert.That(File.Exists(link)).IsFalse();
            ExplorerFiles.CreateShortcut(source, CancellationToken.None);
            await Assert.That(ShortcutIcon.ExecutableTarget(link)).IsEqualTo(source);
            await Assert.That(() => ExplorerFiles.CreateShortcut(source, CancellationToken.None)).Throws<IOException>();
            await Assert.That(() => ExplorerFiles.CreateShortcut(Path.Join(root.FullName, "missing"), CancellationToken.None)).Throws<FileNotFoundException>();
            await Assert.That(static () => ExplorerFiles.CheckShortcutResult(-1)).Throws<IOException>();
            await Assert.That(root.EnumerateFiles("*.partial")).IsEmpty();
        }
        finally
        {
            root.Delete(true);
        }
    }
}
