// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;
using VeyloraRx.Recovery;
using VeyloraRx.Search;

namespace VeyloraRx;

/// <summary>Composition boundary for one Windows session and its two storage roots.</summary>
[System.Diagnostics.DebuggerDisplay("{InstanceName}")]
internal sealed class SessionOptions
{
    /// <summary>Gets the name held for the life of the message loop.</summary>
    internal string InstanceName { get; init; } = @"Local\VeyloraRx.Desktop";

    /// <summary>Gets the directory for roaming preferences.</summary>
    internal string Roaming { get; init; } = Folder(Environment.SpecialFolder.ApplicationData);

    /// <summary>Gets the directory for local files.</summary>
    internal string Local { get; init; } = Folder(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>Gets the factory for session-specific recovery resources.</summary>
    internal Func<IRecoveryHost> OpenRecovery { get; init; } = static () => new WindowsRecoveryPlatform();

    /// <summary>Gets the configured appbar provider.</summary>
    internal IAppBarPlatform Layout { get; init; } = new NativeAppBarPlatform();

    /// <summary>Gets the search input and limits.</summary>
    internal SearchIndexOptions Index { get; init; } = new() { InstalledApplications = InstalledApplications.Read };

    /// <summary>Gets a private command endpoint for isolated sessions.</summary>
    internal string? Endpoint { get; init; }

    /// <summary>Resolves a per-user data directory.</summary>
    /// <param name="root">The known folder.</param>
    /// <returns>The VeyloraRx directory path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Folder(Environment.SpecialFolder root) => Path.Combine(Environment.GetFolderPath(root), "VeyloraRx");
}
