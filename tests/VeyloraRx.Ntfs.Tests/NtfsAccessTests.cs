// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks directory traversal and handle-based file identity under the test identity.</summary>
public sealed class NtfsAccessTests
{
    /// <summary>Rejects non-canonical paths without following aliases or stream syntax.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidPaths()
    {
        var drive = Environment.SystemDirectory[0];
        const int TooLong = 256;
        string[] names = [string.Empty, "relative", @"\", @"\\server", @"\.", @"\..", @"\a:b", @"\a/b", "\\a\0b", $@"\{new string('a', TooLong)}", $@"\{Guid.NewGuid():N}"];
        foreach (var name in names)
        {
            await Assert.That(NtfsAccess.Resolve(drive, name)).IsNull();
        }

        await Assert.That(NtfsAccess.Resolve('?', @"\file")).IsNull();
        await Assert.That(NtfsAccess.Resolve(drive, @"\Users\All Users\desktop.ini")).IsNull();
        await Assert.That(NtfsAccess.Inspect(0)).IsNull();
        await Assert.That(NtfsAccess.Identity(FileAttributes.ReparsePoint, 1, 1)).IsNull();
        var used = Environment.GetLogicalDrives();
        var absent = 'Z';
        while (Array.IndexOf(used, $@"{absent}:\") >= 0)
        {
            absent--;
        }

        await Assert.That(NtfsAccess.Resolve(absent, @"\file")).IsNull();
    }
}
