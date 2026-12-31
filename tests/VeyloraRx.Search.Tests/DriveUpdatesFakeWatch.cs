// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Holds native-event callbacks independently of filesystem timing.</summary>
internal sealed class DriveUpdatesFakeWatch : IDisposable
{
    /// <summary>Gets or sets the create and delete receiver.</summary>
    internal Action<string> Changed { get; set; } = static _ => { };

    /// <summary>Gets or sets the old/new filename receiver.</summary>
    internal Action<string, string> Renamed { get; set; } = static (_, _) => { };

    /// <summary>Gets or sets the lost-event receiver.</summary>
    internal Action Failed { get; set; } = static () => { };

    /// <summary>Gets whether its owner closed the watch.</summary>
    internal bool Disposed { get; private set; }

    /// <summary>Records native watch cleanup.</summary>
    public void Dispose() => Disposed = true;
}
