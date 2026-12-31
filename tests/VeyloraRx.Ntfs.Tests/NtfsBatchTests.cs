// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Verifies sibling checks against real file and directory identities.</summary>
public sealed class NtfsBatchTests
{
    /// <summary>Rejects an openable junction even when its destination is listable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsJunction()
    {
        const int DrivePrefix = 2;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            _ = folder.CreateSubdirectory("target");
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                WorkingDirectory = folder.FullName,
                ArgumentList = { "/d", "/c", "mklink", "/J", "view", "target" },
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            await process.WaitForExitAsync();
            await Assert.That(Directory.Exists(Path.Combine(folder.FullName, "view"))).IsTrue();
            var directory = folder.FullName[DrivePrefix..];
            var drive = folder.FullName[0];
            await Assert.That(NtfsAccess.ResolveDirectory(drive, $@"{directory}\target\")).IsNotNull();
            await Assert.That(NtfsAccess.ResolveDirectory(drive, $@"{directory}\view\")).IsNull();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Checks bit boundaries, stale identities, malformed names and cancellation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ResolvesSiblings()
    {
        const int DrivePrefix = 2;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var drive = folder.FullName[0];
            var directory = $@"{folder.FullName[DrivePrefix..]}\";
            var parent = NtfsAccess.ResolveDirectory(drive, directory).GetValueOrDefault();
            var entries = new (string Name, ulong Reference)[NtfsAccess.BatchSize];
            for (var index = 0; index < entries.Length; index++)
            {
                var name = $"{index}.txt";
                await File.WriteAllTextAsync(Path.Combine(folder.FullName, name), string.Empty, CancellationToken.None);
                var file = NtfsAccess.Resolve(drive, $"{directory}{name}").GetValueOrDefault();
                entries[index] = (name, file.Reference);
            }

            await Assert.That(NtfsAccess.VerifyBatch(drive, directory, parent, entries, CancellationToken.None)).IsEqualTo(ulong.MaxValue);
            entries[0] = (entries[0].Name, entries[1].Reference);
            entries[1] = ("missing", entries[1].Reference);
            entries[^1] = (@"..\0.txt", entries[0].Reference);
            const ulong Expected = 0x7FFFFFFFFFFFFFFC;
            await Assert.That(NtfsAccess.VerifyBatch(drive, directory, parent, entries, CancellationToken.None)).IsEqualTo(Expected);
            var stale = (parent.Serial, parent.Reference ^ 1);
            await Assert.That(NtfsAccess.VerifyBatch(drive, directory, stale, entries, CancellationToken.None)).IsEqualTo(0UL);
            await Assert.That(NtfsAccess.Revalidate(drive, directory, stale, Expected)).IsEqualTo(0UL);
            await Assert.That(NtfsAccess.VerifyBatch(drive, directory, parent, [], CancellationToken.None)).IsEqualTo(0UL);
            await Assert.That(NtfsAccess.ResolveDirectory(drive, directory.AsSpan()[..^1])).IsNull();
            await Assert.That(() => NtfsAccess.VerifyBatch(drive, directory, parent, [.. entries, entries[0]], CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => NtfsAccess.VerifyBatch(drive, directory, parent, entries, new(true))).Throws<OperationCanceledException>();
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
