// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace VeyloraRx.Search;

/// <summary>Owns a recursive filename watch and forwards native event payloads without metadata access.</summary>
internal sealed class DriveUpdatesWatch : IDisposable
{
    /// <summary>The owned native watcher.</summary>
    private readonly FileSystemWatcher _watcher;

    /// <summary>Receives creates and deletes.</summary>
    private readonly Action<string> _changed;

    /// <summary>Receives both sides of a rename.</summary>
    private readonly Action<string, string> _renamed;

    /// <summary>Receives native loss of notifications.</summary>
    private readonly Action _failed;

    /// <summary>Initializes a new instance of the <see cref="DriveUpdatesWatch"/> class.</summary>
    /// <param name="watcher">Native watcher whose ownership is transferred.</param>
    /// <param name="changed">Create and delete receiver.</param>
    /// <param name="renamed">Rename receiver.</param>
    /// <param name="failed">Lost-event receiver.</param>
    internal DriveUpdatesWatch(FileSystemWatcher watcher, Action<string> changed, Action<string, string> renamed, Action failed)
    {
        _watcher = watcher;
        _changed = changed;
        _renamed = renamed;
        _failed = failed;
        try
        {
            watcher.IncludeSubdirectories = true;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes;
            watcher.Created += OnChanged;
            watcher.Deleted += OnChanged;
            watcher.Changed += OnChanged;
            watcher.Renamed += OnRenamed;
            watcher.Error += OnError;
            watcher.EnableRaisingEvents = true;
        }
        catch
        {
            watcher.Dispose();
            throw;
        }
    }

    /// <summary>Closes the native watch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _watcher.Dispose();

    /// <summary>Forwards a create or delete filename.</summary>
    /// <param name="sender">Native sender.</param>
    /// <param name="args">Changed filename.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnChanged(object sender, FileSystemEventArgs args) => _changed(args.FullPath);

    /// <summary>Forwards both old and new names together.</summary>
    /// <param name="sender">Native sender.</param>
    /// <param name="args">Rename filenames.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnRenamed(object sender, RenamedEventArgs args) => _renamed(args.OldFullPath, args.FullPath);

    /// <summary>Forwards a native overflow or disconnected watch.</summary>
    /// <param name="sender">Native sender.</param>
    /// <param name="args">Native error.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnError(object sender, ErrorEventArgs args) => _failed();
}
