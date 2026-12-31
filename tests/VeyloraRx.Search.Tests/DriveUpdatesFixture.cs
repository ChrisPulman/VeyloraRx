// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Owns an isolated folder and explicitly controlled watcher boundaries.</summary>
internal sealed class DriveUpdatesFixture : IDisposable
{
    /// <summary>Bounds asynchronous fixture waits.</summary>
    private const int TimeoutSeconds = 5;

    /// <summary>Signals completed metadata batches.</summary>
    private readonly Channel<bool> _changes = Channel.CreateUnbounded<bool>();

    /// <summary>Initializes a new instance of the <see cref="DriveUpdatesFixture"/> class.</summary>
    internal DriveUpdatesFixture() => Root = Directory.CreateTempSubdirectory("VeyloraRxUpdates-");

    /// <summary>Gets the disposable fixture root.</summary>
    internal DirectoryInfo Root { get; }

    /// <summary>Gets the controlled watcher.</summary>
    internal DriveUpdatesFakeWatch Watch { get; } = new();

    /// <summary>Gets or sets the worker-only metadata boundary.</summary>
    internal Func<string, FileAttributes> Attributes { get; set; } = File.GetAttributes;

    /// <summary>Gets or sets the watcher creation boundary.</summary>
    internal Func<string, Action<string>, Action<string, string>, Action, IDisposable>? WatchFactory { get; set; }

    /// <summary>Gets the owned overlay.</summary>
    internal DriveUpdates? Updates { get; private set; }

    /// <summary>Gets the count of overflow callbacks.</summary>
    internal int Overflows { get; private set; }

    /// <summary>Closes the overlay before removing the fixture directory.</summary>
    public void Dispose()
    {
        Updates?.Dispose();
        Root.Delete(true);
    }

    /// <summary>Creates an overlay using the fixture's controlled boundaries.</summary>
    /// <param name="roots">Optional root override.</param>
    /// <param name="entries">Entry budget.</param>
    /// <param name="characters">Path character budget.</param>
    /// <returns>The initialized overlay.</returns>
    internal async Task<DriveUpdates> StartAsync(string[]? roots = null, int entries = 8192, int characters = 4_194_304)
    {
        Updates = new(
            roots ?? [Root.FullName],
            Path.Combine(Root.FullName, "cache"),
            () => _ = _changes.Writer.TryWrite(true),
            () => Overflows++,
            WatchFactory ?? CreateWatch,
            path => Attributes(path),
            (entries, characters));
        await Updates.Ready.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        return Updates;
    }

    /// <summary>Waits for a completed coalesced batch.</summary>
    /// <returns>Completion before the bounded fixture timeout.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task ChangedAsync() => _changes.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));

    /// <summary>Captures callbacks without creating a native watch.</summary>
    /// <param name="root">Requested root.</param>
    /// <param name="changed">Create and delete callback.</param>
    /// <param name="renamed">Rename callback.</param>
    /// <param name="failed">Native error callback.</param>
    /// <returns>The controlled watch.</returns>
    private DriveUpdatesFakeWatch CreateWatch(string root, Action<string> changed, Action<string, string> renamed, Action failed)
    {
        Watch.Changed = changed;
        Watch.Renamed = renamed;
        Watch.Failed = failed;
        return Watch;
    }
}
