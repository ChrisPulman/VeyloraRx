// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Arranges current workspace tasks and retains one session-local undo snapshot.</summary>
[System.Diagnostics.DebuggerDisplay("Workspace layout; {_undo.Count} undo targets")]
public sealed class WindowLayouts : IDisposable
{
    /// <summary>Stores native placement operations.</summary>
    private readonly IWindowLayoutPlatform _platform;

    /// <summary>Stores the creating UI thread.</summary>
    private readonly int _ownerThread;

    /// <summary>Stores the latest successfully moved task placements.</summary>
    private readonly List<LayoutTarget> _undo = [];

    /// <summary>Detects nested lifetime notifications during native capture or placement.</summary>
    private long _revision;

    /// <summary>Tracks session disposal.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="WindowLayouts"/> class.</summary>
    public WindowLayouts()
        : this(new NativeLayoutPlatform(new LayoutNativeApi(), new WindowCatalog(), new VirtualDesktopPlatform(new DesktopNativeApi())), Environment.CurrentManagedThreadId)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowLayouts"/> class.</summary>
    /// <param name="platform">The placement boundary.</param>
    /// <param name="ownerThread">The creating UI thread.</param>
    internal WindowLayouts(IWindowLayoutPlatform platform, int ownerThread)
    {
        _platform = platform;
        _ownerThread = ownerThread;
    }

    /// <summary>Arranges the foreground monitor's eligible tasks.</summary>
    /// <param name="kind">The requested layout.</param>
    /// <returns>The count of accepted task placements.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Arrange(WindowLayoutKind kind) => Arrange(kind, 0);

    /// <summary>Arranges eligible tasks on a known window's monitor, falling back to foreground.</summary>
    /// <param name="kind">The requested layout.</param>
    /// <param name="anchor">A live preferred monitor-selection window.</param>
    /// <returns>The count of accepted task placements.</returns>
    public int Arrange(WindowLayoutKind kind, nint anchor)
    {
        if (!CanUse() || !Enum.IsDefined(kind))
        {
            return 0;
        }

        var revision = _revision;
        var workspace = _platform.Capture(anchor);
        var rectangles = WindowLayoutGeometry.Create(kind, workspace.Area, workspace.Targets.Count);
        var moved = 0;
        for (var index = 0; index < rectangles.Length; index++)
        {
            var target = workspace.Targets[index];
            var rectangle = rectangles[index];
            if (rectangle.Right <= rectangle.Left || rectangle.Bottom <= rectangle.Top || !TryPlace(in target, in rectangle, workspace, revision))
            {
                continue;
            }

            if (moved == 0)
            {
                _undo.Clear();
            }

            _undo.Add(target);
            moved++;
        }

        return moved;
    }

    /// <summary>Snaps a matching task within its monitor work area and retains one undo snapshot.</summary>
    /// <param name="item">The task with captured process lifetime and native thread identity.</param>
    /// <param name="zone">The requested work-area zone.</param>
    /// <returns>Whether the matching task placement was accepted.</returns>
    public bool Snap(WindowItem item, SnapZone zone)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!CanUse() || !Enum.IsDefined(zone) || !HasIdentity(item))
        {
            return false;
        }

        var revision = _revision;
        var workspace = _platform.Capture(item);
        if (workspace.Targets.Count != 1 || workspace.Targets[0].Window != item || !WindowLayoutGeometry.TrySnap(zone, workspace.Area, out var rectangle))
        {
            return false;
        }

        var target = workspace.Targets[0];
        if (!TryPlace(in target, in rectangle, workspace, revision))
        {
            return false;
        }

        _undo.Clear();
        _undo.Add(target);
        return true;
    }

    /// <summary>Discards the previous lifetime of a created or destroyed window on the owning UI thread.</summary>
    /// <param name="window">Handle delivered by the window event hook.</param>
    public void ForgetWindow(nint window)
    {
        if (!CanUse())
        {
            return;
        }

        _revision++;
        for (var index = _undo.Count - 1; index >= 0; index--)
        {
            if (_undo[index].Window.Handle == window)
            {
                _undo.RemoveAt(index);
            }
        }
    }

    /// <summary>Restores the latest layout's matching task identities once.</summary>
    /// <returns>The count of accepted restorations.</returns>
    public int Undo()
    {
        if (!CanUse())
        {
            return 0;
        }

        var restored = 0;

        // Consume before crossing the native boundary. A nested event can retire another target.
        while (_undo.Count != 0)
        {
            var target = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
            if (_platform.Restore(in target))
            {
                restored++;
            }
        }

        return restored;
    }

    /// <summary>Ends this UI-thread session and discards undo data.</summary>
    public void Dispose()
    {
        if (Environment.CurrentManagedThreadId != _ownerThread)
        {
            return;
        }

        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _undo.Clear();
        _platform.Dispose();
    }

    /// <summary>Checks complete identity before capturing a single task.</summary>
    /// <param name="item">The task snapshot.</param>
    /// <returns>Whether every required identity component is known.</returns>
    private static bool HasIdentity(WindowItem item) => item.Handle != 0 && item.ProcessId != 0 && item.ProcessStartTime > 0 && item.ThreadId != 0;

    /// <summary>Stops a stale batch if native calls dispatch window lifetime events.</summary>
    /// <param name="target">Captured task.</param>
    /// <param name="rectangle">Destination.</param>
    /// <param name="workspace">Original display.</param>
    /// <param name="revision">Lifetime revision before capture.</param>
    /// <returns>Whether the placement was accepted without an intervening lifetime change.</returns>
    private bool TryPlace(in LayoutTarget target, in LayoutRectangle rectangle, LayoutWorkspace workspace, long revision) =>
        revision == _revision && _platform.Apply(in target, in rectangle, workspace) && revision == _revision;

    /// <summary>Checks lifetime and UI-thread ownership.</summary>
    /// <returns>Whether a session operation is allowed.</returns>
    private bool CanUse() => Volatile.Read(ref _disposed) == 0 && Environment.CurrentManagedThreadId == _ownerThread;
}
