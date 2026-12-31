// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Owns one local watcher without allocating tasks for filesystem events.</summary>
[System.Diagnostics.DebuggerDisplay("IndexWatcher: {_watcher.Path}")]
internal sealed class IndexWatcher : IDisposable
{
    /// <summary>Native directory change source.</summary>
    private readonly FileSystemWatcher _watcher;

    /// <summary>Root invalidation callback.</summary>
    private readonly Action _changed;

    /// <summary>Overflow recovery callback.</summary>
    private readonly Action _failed;

    /// <summary>Initializes a new instance of the <see cref="IndexWatcher"/> class.</summary>
    /// <param name="root">Existing local root.</param>
    /// <param name="changed">Change notification.</param>
    /// <param name="failed">Overflow or watcher failure notification.</param>
    internal IndexWatcher(string root, Action changed, Action failed)
    {
        _changed = changed;
        _failed = failed;
        _watcher = new(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
        _watcher.Created += OnChanged;
        _watcher.Deleted += OnChanged;
        _watcher.Renamed += OnChanged;
        _watcher.Error += OnError;
        _watcher.EnableRaisingEvents = true;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _watcher.Dispose();

    /// <summary>Routes entry changes into one bounded dirty-root set.</summary>
    /// <param name="sender">Watcher.</param>
    /// <param name="args">Entry event.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void OnChanged(object sender, FileSystemEventArgs args) => _changed();

    /// <summary>Routes watcher errors into explicit root repair.</summary>
    /// <param name="sender">Watcher.</param>
    /// <param name="args">Watcher failure.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void OnError(object sender, ErrorEventArgs args) => _failed();
}
