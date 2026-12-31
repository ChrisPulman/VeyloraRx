// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Owns every real path touched by a scanner test.</summary>
internal sealed class DriveScanFixture : IDisposable
{
    /// <summary>Gets the isolated temporary test root.</summary>
    internal string Root { get; } = Directory.CreateTempSubdirectory("VeyloraRx-DriveScan-").FullName;

    /// <summary>Removes temporary files after restoring writable attributes.</summary>
    public void Dispose()
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(
            Root,
            "*",
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            System.IO.File.SetAttributes(path, FileAttributes.Normal);
        }

        Directory.Delete(Root, true);
    }

    /// <summary>Creates a file entirely inside the temporary fixture.</summary>
    /// <param name="name">The relative file path.</param>
    /// <param name="attributes">The requested metadata.</param>
    /// <returns>The fully qualified fixture path.</returns>
    internal string File(string name, FileAttributes attributes = FileAttributes.Normal)
    {
        var path = Path.Combine(Root, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, "fixture");
        System.IO.File.SetAttributes(path, attributes);
        return path;
    }
}
