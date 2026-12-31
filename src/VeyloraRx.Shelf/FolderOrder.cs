// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Shelf;

/// <summary>Specifies the ordering of a directory snapshot, with folders always first.</summary>
public enum FolderOrder
{
    /// <summary>Orders by filename, ignoring case.</summary>
    Name = 0,

    /// <summary>Orders by modification time, newest first.</summary>
    Modified = 1,

    /// <summary>Orders by file size, largest first.</summary>
    Size = 2,

    /// <summary>Orders by the final filename extension, ignoring case.</summary>
    Type = 3,
}
