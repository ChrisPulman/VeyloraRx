// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>A pinned target, a group of running windows, or both.</summary>
/// <param name="Pin">An optional persistent launch target.</param>
/// <param name="Task">The preferred running window.</param>
/// <param name="Count">Number of matching windows on this monitor.</param>
internal readonly record struct DockEntry(string? Pin, WindowItem? Task, int Count)
{
    /// <summary>Gets the accessible caption, computed only when a button changes.</summary>
    internal string Caption => Count > 1 ? $"({Count})  {Task!.Title}" : Task?.Title ?? InstalledApplications.Caption(Pin!);
}
