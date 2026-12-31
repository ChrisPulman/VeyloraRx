// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search.Tests;

/// <summary>Models deterministic filesystem changes and overflow without timing races.</summary>
/// <param name="changed">Change callback.</param>
/// <param name="failed">Failure callback.</param>
internal sealed class FakeWatcher(Action changed, Action failed) : IDisposable
{
    /// <summary>Gets the change notification.</summary>
    internal Action Changed { get; } = changed;

    /// <summary>Gets the watcher failure notification.</summary>
    internal Action Failed { get; } = failed;

    /// <summary>Gets a value indicating whether the watcher was disposed.</summary>
    internal bool Disposed { get; private set; }

    /// <inheritdoc/>
    public void Dispose() => Disposed = true;
}
