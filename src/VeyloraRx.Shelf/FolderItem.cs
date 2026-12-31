// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Shelf;

/// <summary>Contains entry metadata without opening file contents or retaining a full path.</summary>
/// <param name="Name">The filename, including its extension.</param>
/// <param name="IsDirectory">Whether the entry is a directory.</param>
/// <param name="Size">The file size in bytes, or zero for directories.</param>
/// <param name="ModifiedTicks">The last-write timestamp, expressed as UTC ticks.</param>
[DebuggerDisplay("{Name,nq} (Directory = {IsDirectory}, Size = {Size})")]
public readonly record struct FolderItem(string Name, bool IsDirectory, long Size, long ModifiedTicks)
{
    /// <summary>Gets provider attributes returned by the directory enumeration.</summary>
    public FileAttributes Attributes { get; init; }
}
