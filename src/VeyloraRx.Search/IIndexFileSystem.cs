// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Separates volatile filesystem operations from bounded traversal.</summary>
internal interface IIndexFileSystem
{
    /// <summary>Reads entry attributes.</summary>
    /// <param name="path">Entry path.</param>
    /// <returns>Current attributes.</returns>
    FileAttributes GetAttributes(string path);

    /// <summary>Enumerates a directory.</summary>
    /// <param name="path">Directory.</param>
    /// <returns>Immediate entries.</returns>
    IEnumerable<string> Enumerate(string path);
}
