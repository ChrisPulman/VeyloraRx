// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Defines snapshots and identity-checked placement operations.</summary>
internal interface IWindowLayoutPlatform : IDisposable
{
    /// <summary>Captures the selected monitor's current desktop tasks.</summary>
    /// <param name="anchor">A preferred live monitor-selection window.</param>
    /// <returns>The current workspace.</returns>
    LayoutWorkspace Capture(nint anchor);

    /// <summary>Captures only a matching task and its monitor without enumerating other windows.</summary>
    /// <param name="item">The task with complete captured lifetime and thread identity.</param>
    /// <returns>The task workspace, or an empty workspace when validation fails.</returns>
    LayoutWorkspace Capture(WindowItem item);

    /// <summary>Applies screen geometry without activating a task.</summary>
    /// <param name="target">The captured task identity.</param>
    /// <param name="rectangle">The requested perimeter.</param>
    /// <param name="workspace">The captured monitor coordinate space.</param>
    /// <returns>Whether Windows accepted the placement.</returns>
    bool Apply(in LayoutTarget target, in LayoutRectangle rectangle, LayoutWorkspace workspace);

    /// <summary>Restores a matching task's complete placement.</summary>
    /// <param name="target">The saved identity and placement.</param>
    /// <returns>Whether Windows accepted restoration.</returns>
    bool Restore(in LayoutTarget target);
}
