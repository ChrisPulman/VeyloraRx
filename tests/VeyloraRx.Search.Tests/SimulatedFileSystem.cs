// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search.Tests;

/// <summary>Models volatile and reparse-point locations without touching OS permissions.</summary>
/// <param name="root">Existing root.</param>
/// <param name="mode">Scenario.</param>
internal sealed class SimulatedFileSystem(string root, string mode) : IIndexFileSystem
{
    /// <inheritdoc/>
    public FileAttributes GetAttributes(string path) => mode switch
    {
        "root-link" => FileAttributes.ReparsePoint,
        "child-link" when path != root => FileAttributes.ReparsePoint,
        _ => FileAttributes.Directory,
    };

    /// <inheritdoc/>
    public IEnumerable<string> Enumerate(string path) => mode switch
    {
        "io" => throw new IOException("Directory disappeared"),
        "denied" => throw new UnauthorizedAccessException("Access denied"),
        _ => [Path.Combine(path, "child")],
    };
}
