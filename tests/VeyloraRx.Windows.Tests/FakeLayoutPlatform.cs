// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Records layout requests without changing any windows.</summary>
[System.Diagnostics.DebuggerDisplay("Fake layout platform")]
internal sealed class FakeLayoutPlatform : IWindowLayoutPlatform
{
    /// <summary>Gets or sets the captured workspace.</summary>
    internal LayoutWorkspace Workspace { get; set; } = new(1, new(-1, -1, 1, 1), 0, 0, []);

    /// <summary>Gets or sets a failed task identity.</summary>
    internal long FailedHandle { get; set; }

    /// <summary>Gets the preferred monitor anchor.</summary>
    internal long Anchor { get; private set; }

    /// <summary>Gets whether disposal occurred.</summary>
    internal bool Disposed { get; private set; }

    /// <summary>Gets or sets a simulated nested window notification.</summary>
    internal Action<nint>? DuringApply { get; set; }

    /// <summary>Gets requested placements.</summary>
    internal List<LayoutRectangle> Applied { get; } = [];

    /// <summary>Gets requested restoration identities.</summary>
    internal List<LayoutTarget> Restored { get; } = [];

    /// <inheritdoc />
    public LayoutWorkspace Capture(nint anchor)
    {
        Anchor = anchor;
        return Workspace;
    }

    /// <inheritdoc />
    public LayoutWorkspace Capture(WindowItem item)
    {
        Anchor = item.Handle;
        return Workspace;
    }

    /// <inheritdoc />
    public bool Apply(in LayoutTarget target, in LayoutRectangle rectangle, LayoutWorkspace workspace)
    {
        Applied.Add(rectangle);
        DuringApply?.Invoke((nint)target.Window.Handle);
        return target.Window.Handle != FailedHandle;
    }

    /// <inheritdoc />
    public bool Restore(in LayoutTarget target)
    {
        Restored.Add(target);
        return target.Window.Handle != FailedHandle;
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}
