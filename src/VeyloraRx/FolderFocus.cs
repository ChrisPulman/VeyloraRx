// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Identifies one child to select when its parent directory arrives.</summary>
/// <param name="Name">Exact child name, including any extension.</param>
/// <param name="Folder">Whether the child must be a directory.</param>
/// <param name="Hidden">Include hidden entries as in the originating window.</param>
internal readonly record struct FolderFocus(string Name, bool Folder, bool Hidden);
