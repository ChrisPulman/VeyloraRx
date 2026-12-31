// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Local filesystem adapter.</summary>
internal sealed class IndexFileSystem : IIndexFileSystem
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public FileAttributes GetAttributes(string path) => File.GetAttributes(path);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IEnumerable<string> Enumerate(string path) => Directory.EnumerateFileSystemEntries(path);
}
