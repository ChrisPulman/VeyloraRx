// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>The kind of indexed target.</summary>
public enum SearchResultKind
{
    /// <summary>A desktop shortcut, executable or supplied packaged application.</summary>
    Application = 0,
    /// <summary>A local file.</summary>
    File = 1,
}
