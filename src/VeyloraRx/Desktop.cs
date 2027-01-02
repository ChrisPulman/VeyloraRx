// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveUI.Primitives;
using VeyloraRx.Clipboard;
using VeyloraRx.Core;
using VeyloraRx.Events;
using VeyloraRx.Layout;
using VeyloraRx.Metrics;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Owns the session's HWNDs and message pump on a single STA.</summary>
internal sealed partial class Desktop : IDisposable
{
    /// <summary>Defines the open settings.</summary>
    internal const uint OpenSettings = 0x8001;

    /// <summary>Asks the host to release its shell surfaces.</summary>
    internal const uint RevealMessage = 0x8002;

    /// <summary>Routes shared AppsFolder notifications to the STA.</summary>
    internal const uint PackagesMessage = 0x8008;

    /// <summary>Routes shared Recycle Bin notifications to the desktop thread.</summary>
    internal const uint RecycleMessage = 0x800A;

    /// <summary>Defines the close message.</summary>
    private const uint CloseMessage = 0x10;

    /// <summary>Defines the app bar message.</summary>
    private const uint AppBarMessage = 0x8003;

    /// <summary>Defines the window change.</summary>
    private const uint WindowChange = 0x8004;

    /// <summary>Defines the drain message.</summary>
    private const uint DrainMessage = 0x8005;

    /// <summary>Rebuilds monitor surfaces after native topology changes settle.</summary>
    private const uint LayoutMessage = 0x8006;

    /// <summary>Defines the procedure.</summary>
    private const int Procedure = -4;

    /// <summary>Defines the hide.</summary>
    private const int Hide = 0;

    /// <summary>Defines the show without activation.</summary>
    private const int ShowWithoutActivation = 8;

    /// <summary>Defines the show normal.</summary>
    private const int ShowNormal = 1;

    /// <summary>Defines the tick interval.</summary>
    private const int TickInterval = 1000;

    /// <summary>Tracks the current.</summary>
    [ThreadStatic]
    private static Desktop? _current;

    /// <summary>Tracks the model.</summary>
    private readonly ShellModel _model;

    /// <summary>Reuses the same dock layout buffer across displays and foreground changes.</summary>
    private readonly DockProjection _projection = new();

    /// <summary>Owns copied native icons until eviction, session change or shutdown.</summary>
    private readonly ApplicationIcons _icons;

    /// <summary>Tracks the recovery.</summary>
    private readonly RecoverySession _recovery;

    /// <summary>Tracks the tasks.</summary>
    private readonly Windows.WindowCatalog _tasks;

    /// <summary>Tracks the lifetime.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Tracks the layout.</summary>
    private readonly IAppBarPlatform _layout;

    /// <summary>Each attached screen gets independent windows and DPI resources.</summary>
    private readonly List<DisplayStrip> _strips = [];

    /// <summary>Owner-thread virtual desktop manager.</summary>
    private readonly Windows.VirtualDesktops _desktops;

    /// <summary>Page binding for the lifetime of the native shell.</summary>
    private IDisposable? _pagesBinding;

    /// <summary>Launcher query binding.</summary>
    private IDisposable? _queryBinding;

    /// <summary>Launcher selection binding.</summary>
    private IDisposable? _selectionBinding;

    /// <summary>Lazily owns the latest arrangement for a one-step undo.</summary>
    private Windows.WindowLayouts? _arrangements;

    /// <summary>Tracks the events.</summary>
    private WindowEvents? _events;

    /// <summary>Owns the optional AppsFolder notification registration.</summary>
    private PackageEvents? _packages;

    /// <summary>One lazy Recycle Bin listener shared by all drive pickers.</summary>
    private PackageEvents? _recycleBin;

    /// <summary>Tracks lock and disconnect events for the lifetime of the first bar.</summary>
    private ClipboardSessionNotifications? _sessions;

    /// <summary>Shared launcher resources follow the originating display.</summary>
    private Palette _palette = null!;

    /// <summary>Snapshot refreshed on display and work area updates.</summary>
    private DisplayMonitor[] _screens = [];

    /// <summary>Preferred display for the launcher.</summary>
    private DisplayMonitor _active;

    /// <summary>Guards against nested display notifications.</summary>
    private int _arranging;

    /// <summary>Coalesces topology change messages.</summary>
    private bool _pendingLayout;

    /// <summary>Tracks the panel owner.</summary>
    private OwnedWindow? _panelOwner;

    /// <summary>Tracks the resume owner.</summary>
    private OwnedWindow? _resumeOwner;

    /// <summary>Stores the original STATIC class procedure for unhandled messages.</summary>
    private nint _previous;

    /// <summary>Prevents takeover throughout a safe session.</summary>
    private bool _safe;

    /// <summary>Cancellation signal retained until the current guard handshake returns.</summary>
    private EventWaitHandle? _activationRequest;

    /// <summary>Prevents reactivation between a lock and a verified unlock.</summary>
    private bool _sessionLocked;

    /// <summary>Tracks the revealed.</summary>
    private bool _revealed;

    /// <summary>Prevents nested activation while Windows controls are being restored.</summary>
    private int _releasing;

    /// <summary>Tracks the disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="Desktop"/> class.</summary>
    /// <param name="model">The model.</param>
    /// <param name="recovery">The recovery.</param>
    /// <param name="tasks">Window operations for this logon session.</param>
    /// <param name="desktops">Virtual desktop manager owned by this UI thread.</param>
    /// <param name="layout">Provider for native edge reservations.</param>
    /// <param name="arrangements">Window placement and undo operations.</param>
    /// <param name="iconLoader">The background shell icon provider.</param>
    internal Desktop(
        ShellModel model,
        RecoverySession recovery,
        Windows.WindowCatalog? tasks = null,
        Windows.VirtualDesktops? desktops = null,
        IAppBarPlatform? layout = null,
        Windows.WindowLayouts? arrangements = null,
        Func<Windows.WindowItem?, string, int, Windows.ApplicationIcon?>? iconLoader = null)
    {
        _model = model;
        _commands = new(_inbox.Enqueue, DispatchCommand);
        ShowThumbnail = _preview.ShowOverlay;
        _icons = new(iconLoader ?? new Windows.ApplicationIconSource(new Windows.ApplicationIconApi { ShellFolders = WindowsShortcuts.ShellIcons }).Load, IconsReady);
        _recovery = recovery;
        _arrangements = arrangements;
        _tasks = tasks ?? new();
        _desktops = desktops ?? new();
        _layout = layout ?? new NativeAppBarPlatform();
        ReadClipboard = model.History.Capture;
    }

    /// <summary>Gets the current monitor inventory provider.</summary>
    internal Func<DisplayMonitor[]> EnumerateDisplays { get; init; } = MonitorTopology.Enumerate;

    /// <summary>Gets the foreground source for workspace transitions.</summary>
    internal Func<nint> Foreground { get; init; } = GetForegroundWindow;

    /// <summary>Gets the owner monitor for a native window.</summary>
    internal Func<nint, nint> MonitorForWindow { get; init; } = MonitorTopology.ForWindow;

    /// <summary>Gets the sampler that owns the last CPU observation.</summary>
    internal Func<SystemSample> ReadMetrics { get; init; } = new SystemSampler().Read;

    /// <summary>Gets the owner of the session privacy subscription.</summary>
    internal Func<nint, ClipboardHistory, ClipboardSessionNotifications> ObserveSession { get; init; } = static (window, history) => new(window, history);

    /// <summary>Gets the watchdog tick registration required before takeover.</summary>
    internal Func<nint, bool> StartTicks { get; init; } = static window => SetTimer(window, 1, TickInterval, 0) != 0;

    /// <summary>Gets the session owner's borrowed event for early or undelivered recovery requests.</summary>
    internal EventWaitHandle? RevealRequest { get; init; }

    /// <summary>Gets the panel.</summary>
    internal nint Panel => _panelOwner?.Window ?? 0;

    /// <summary>Gets the resume window.</summary>
    internal nint ResumeWindow => _resumeOwner?.Window ?? 0;

    /// <summary>Gets the primary bar while windows are alive.</summary>
    internal nint Bar => _strips.Count == 0 ? 0 : _strips[0].Header;

    /// <summary>Gets or sets the edit.</summary>
    private nint Edit { get; set; }

    /// <summary>Gets or sets the list window.</summary>
    private nint ListWindow { get; set; }

    /// <summary>Gets the state.</summary>
    private ShellState State => _model.State;

    /// <summary>Gets whether an independent launch requested native access.</summary>
    private bool RevealPending => RevealRequest?.WaitOne(0) == true;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Volatile.Write(ref _releasing, 1);
        try
        {
            ReleaseEdges();
        }
        finally
        {
            try
            {
                _recovery.Restore();
            }
            finally
            {
                DisposeResources();
            }
        }
    }

    /// <summary>Preserves WM_QUIT exit codes and reports GetMessage failure.</summary>
    /// <param name="result">Native GetMessage result.</param>
    /// <param name="word">Exit status from WM_QUIT.</param>
    /// <returns>Process status.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int PumpStatus(int result, nuint word) => result < 0 ? 1 : (int)word;

    /// <summary>Retires stale placements before Windows can reuse a task identity in a later refresh.</summary>
    /// <param name="window">Window reported by the session hook.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ForgetPlacement(nint window) => _arrangements?.ForgetWindow(window);

    /// <summary>Initializes the session windows before registering any system listeners.</summary>
    /// <param name="safe">Whether to keep Explorer controls visible for this session.</param>
    /// <param name="observe">Start listening before taking the first task snapshot.</param>
    internal void Prepare(bool safe, bool observe = false)
    {
        _safe = safe;
        SetHost(this);
        CreateSurfaces();
        _sessions = ObserveSession(Bar, _model.History);
        Bind();
        if (observe)
        {
            _events = new(Bar, WindowChange) { LifetimeChanged = ForgetPlacement };
            if (IndexOptions.InstalledApplications is not null)
            {
                _packages = new(Bar, PackagesMessage);
                ReadPackageChange = _packages.Consume;
            }
        }

        RefreshTasks();
        Arrange();
        ShowBars();
        _ = UpdateWindow(Bar);
    }

    /// <summary>Creates the desktop and enters its STA message loop.</summary>
    /// <param name="safe">Whether to keep Explorer controls visible.</param>
    /// <returns>The process exit code.</returns>
    internal int Run(bool safe)
    {
        Prepare(safe, true);
        if (!StartTicks(Bar))
        {
            _safe = true;
            _model.AddAlert("Windows controls remain visible. VeyloraRx could not start its recovery timer.");
        }

        const uint ExplorerKey = 0x45;
        const uint ControlAltNoRepeat = 0x4003;
        _ = RegisterHotKey(Bar, 1, ControlAltNoRepeat, 0x20);
        _ = RegisterHotKey(Bar, FileWindowButton, ControlAltNoRepeat, ExplorerKey);
        _ = AddClipboardFormatListener(Bar);
        DragAcceptFiles(Panel, 1);
        StartWorkers();
        if (_revealed || RevealPending)
        {
            Reveal();
        }
        else if (_safe)
        {
            Open(ShellPage.Search);
        }
        else
        {
            _ = TakeOver();
        }

        return Pump();
    }

    /// <summary>Translates and dispatches messages on the window thread.</summary>
    /// <returns>The resulting pump value.</returns>
    internal int Pump()
    {
        int result;
        NativeMessage message;
        while ((result = GetMessage(out message, 0, 0, 0)) > 0)
        {
            _inbox.RetryPost();
            if (RouteKey(in message, out var passThrough) || (!passThrough && _model.State.IsOpen && IsDialogMessage(Panel, ref message) != 0))
            {
                continue;
            }

            _ = TranslateMessage(in message);
            _ = DispatchMessage(in message);
        }

        return PumpStatus(result, message.Word);
    }

    /// <summary>Sets the callback target for this thread.</summary>
    /// <param name="host">The host.</param>
    private static void SetHost(Desktop? host) => _current = host;

    /// <summary>Prevents managed exceptions from crossing the native callback boundary.</summary>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    /// <param name="data">The data.</param>
    /// <returns>The resulting dispatch value.</returns>
    [UnmanagedCallersOnly]
    private static nint Dispatch(nint window, uint message, nuint word, nint data)
    {
        var host = _current!;
        try
        {
            return host._explorers.TryGetValue(window, out var explorer)
                ? explorer.Handle(message, word, data)
                : host.Handle(window, message, word, data);
        }
        catch (Exception error)
        {
            // Never unwind across the native window procedure. Exit through the recovery transaction.
            System.Diagnostics.Trace.TraceError("Desktop failure {0}", error.HResult);
            PostQuitMessage(1);
            return 0;
        }
    }

    /// <summary>Subscribes the native surfaces to reactive navigation state.</summary>
    private void Bind()
    {
        _pagesBinding = State.Pages.Subscribe(PageChanged);
        _queryBinding = State.Queries.Subscribe(_ => QueryChanged());
        _selectionBinding = State.Selections.Subscribe(SelectRow);
    }

    /// <summary>Shares the pending cancellation event with every guard and taskbar ownership check.</summary>
    /// <returns>Whether recovery acquired ownership.</returns>
    private bool BeginGuard()
    {
        using var local = RevealRequest is null ? new ManualResetEvent(false) : null;
        _activationRequest = RevealRequest ?? local;
        try
        {
            return _recovery.Begin(Bar, RevealMessage, _activationRequest);
        }
        finally
        {
            _activationRequest = null;
        }
    }

    /// <summary>Acquires appbar space once the recovery guard is armed.</summary>
    /// <returns>Whether the requested session mode is ready.</returns>
    private bool TakeOver()
    {
        if (!_model.Settings.Takeover || _safe)
        {
            return !RevealPending;
        }

        var started = BeginGuard();
        if (_revealed || RevealPending)
        {
            Reveal();
            return false;
        }

        if (!started)
        {
            ShowBars();
            _model.AddAlert("Windows controls remain available. Recovery was not ready.");
            return false;
        }

        if (!CanReserveEdges())
        {
            return false;
        }

        Arrange();
        return ReserveEdges();
    }

    /// <summary>Returns native access whenever a reservation no longer has healthy ownership.</summary>
    /// <param name="verifyExplorer">Revalidate all taskbars at layout boundaries.</param>
    /// <returns>Whether another appbar operation may proceed.</returns>
    private bool CanReserveEdges(bool verifyExplorer = false)
    {
        if (_revealed || RevealPending || !(verifyExplorer ? _recovery.CheckHealth() : _recovery.HasGuardLease))
        {
            Reveal();
            return false;
        }

        return true;
    }

    /// <summary>Shows the bar and dock without stealing foreground activation.</summary>
    private void ShowBars()
    {
        foreach (var strip in _strips)
        {
            if (!CanShowBars())
            {
                return;
            }

            strip.Show(strip.Fullscreen ? Hide : ShowWithoutActivation);
        }

        _ = CanShowBars();
    }

    /// <summary>Checks native access requests around window visibility changes.</summary>
    /// <returns>Whether shell surfaces may remain visible.</returns>
    private bool CanShowBars()
    {
        if (_revealed || RevealPending || (_recovery.IsActive && !_recovery.HasGuardLease))
        {
            Reveal();
            return false;
        }

        return true;
    }

    /// <summary>Retires the host resources even if restoration reports an error.</summary>
    private void DisposeResources()
    {
        _commands.Stop();
        _inbox.Attach(0);
        StopObservers();
        _locationChanges.Dispose();
        _driveChanges.Dispose();
        _iconChanges.Dispose();
        _transferProgress.Dispose();
        _transferCompletion.Dispose();
        _pagesBinding?.Dispose();
        _queryBinding?.Dispose();
        _selectionBinding?.Dispose();

        if (Bar != 0)
        {
            _ = KillTimer(Bar, 1);
            _ = UnregisterHotKey(Bar, FileWindowButton);
            _ = UnregisterHotKey(Bar, 1);
            _ = RemoveClipboardFormatListener(Bar);
        }

        StopPanelMotion();
        _panelOwner?.Dispose();
        _resumeOwner?.Dispose();
        RetireStrips(0);
        _arrangements?.Dispose();
        _desktops.Dispose();
        _palette?.Dispose();
        _lifetime.Dispose();
        SetHost(null);
    }

    /// <summary>Attempts every monitor even when an earlier removal fails.</summary>
    /// <exception cref="AggregateException">One or more displays could not release their reservations.</exception>
    private void ReleaseEdges()
    {
        List<Exception>? failures = null;
        foreach (var strip in _strips)
        {
            failures = strip.Release(failures);
        }

        DisplayStrip.ReportFailures(failures);
    }

    /// <summary>Releases shell ownership until explicit resume.</summary>
    private void Reveal()
    {
        _ = Interlocked.Increment(ref _revealGeneration);
        if (_activationRequest is { } cancellation)
        {
            // Never acknowledge a synchronous Reveal before the guard observes it.
            _revealed = true;
            _ = cancellation.Set();
            return;
        }

        if (Interlocked.Exchange(ref _releasing, 1) != 0)
        {
            return;
        }

        _revealed = true;
        try
        {
            try
            {
                CancelFileInput();
                _ = RevealRequest?.Reset();
                State.Close();
            }
            finally
            {
                WithdrawSurfaces();
            }

            _ = ShowWindow(ResumeWindow, ShowWithoutActivation);
        }
        finally
        {
            Volatile.Write(ref _releasing, 0);
        }
    }

    /// <summary>Returns taskbar ownership even when a reservation callback fails.</summary>
    private void WithdrawSurfaces()
    {
        try
        {
            ReleaseEdges();
        }
        finally
        {
            try
            {
                foreach (var strip in _strips)
                {
                    strip.Show(Hide);
                }
            }
            finally
            {
                if (_recovery.IsActive)
                {
                    _recovery.Reveal();
                }
            }
        }
    }

    /// <summary>Checks the takeover prerequisites again after revealing Windows.</summary>
    private void Resume()
    {
        if (Volatile.Read(ref _releasing) != 0 || !_revealed || _activationRequest is not null || _sessionLocked)
        {
            return;
        }

        if (RevealPending)
        {
            Reveal();
            return;
        }

        _revealed = false;
        if (!TakeOver())
        {
            if (!_revealed)
            {
                Reveal();
            }

            return;
        }

        _ = ShowWindow(ResumeWindow, Hide);
        ShowBars();
    }

    /// <summary>Checks recovery health and advances visible time-dependent state.</summary>
    private void OnTick()
    {
        if (!_revealed && (RevealPending || (_recovery.IsActive && !_recovery.CheckHealth())))
        {
            Reveal();
        }

        var now = Environment.TickCount64;
        ExpireConfirmation(now);
        CheckTimers(now);
        if (_revealed)
        {
            return;
        }

        CollapseIdleDocks();
        RefreshStatus();
        if (State.Page == ShellPage.Performance || (State.Page is ShellPage.Plans or ShellPage.Calendar && !State.Query.AsSpan().TrimStart().StartsWith("+", StringComparison.Ordinal)))
        {
            Refresh();
        }
    }

    /// <summary>Coalesces changes into one task snapshot.</summary>
    private void RefreshTasks()
    {
        _events?.Acknowledge();
        SynchronizeWorkspace();
        _model.Windows = _tasks.GetWindows(Bar);
        UpdateDock();
        if (State.Page == ShellPage.Windows || (State.Page == ShellPage.Search && State.Query.StartsWith('@')))
        {
            Refresh();
        }
    }

    /// <summary>Processes input and paint requests for shell surfaces.</summary>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    /// <param name="data">The data.</param>
    /// <returns>The resulting handle value.</returns>
    private unsafe nint Handle(nint window, uint message, nuint word, nint data)
    {
        switch (message)
        {
            case 0x0200:
            {
                ExpandDock(window);
                return 0;
            }

            case CloseMessage:
            {
                if (window == Panel)
                {
                    State.Close();
                }
                else
                {
                    QuitDesktop();
                }

                return 0;
            }

            case 0x000F:
            {
                PaintSurface(window);
                return 0;
            }

            case 0x0014:
            {
                return 1;
            }

            case 0x002B:
            {
                DrawControl(window, in *(DrawRequest*)data);
                return 1;
            }

            case 0x0133 or 0x0134 or 0x0138:
            {
                return _palette.Apply((nint)word, message == 0x0133);
            }

            case 0x0111:
            {
                Command(window, (int)(word & 0xFFFF), (int)(word >> 16));
                return 0;
            }

            default:
            {
                return HandleSession(window, message, word, data);
            }
        }
    }

    /// <summary>Processes shell callbacks and passes unhandled messages to Windows.</summary>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    /// <param name="data">The data.</param>
    /// <returns>The resulting handle session value.</returns>
    private nint HandleSession(nint window, uint message, nuint word, nint data)
    {
        switch (message)
        {
            case FileContextMessage when (nint)word == ListWindow:
            {
                CompactContext(data);
                break;
            }

            case RevealMessage:
            {
                Reveal();
                break;
            }

            case OpenSettings:
            {
                Open(ShellPage.Settings);
                break;
            }

            case AppBarMessage:
            {
                AppBarChanged(window, message, word);
                break;
            }

            case RecycleMessage or PackagesMessage:
            {
                OnShellChange(message, word, data);
                break;
            }

            case IconsMessage:
            {
                RepaintIcons();
                break;
            }

            case WindowChange:
            {
                RefreshTasks();
                break;
            }

            case Windows.TransferMeter.Changed:
            {
                UpdateProgress();
                break;
            }

            case DrainMessage:
            {
                Drain();
                break;
            }

            default:
            {
                return HandleNotification(window, message, word, data);
            }
        }

        return 0;
    }

    /// <summary>Opens the requested shell surface on the pointer monitor.</summary>
    /// <param name="id">Registered shortcut identifier.</param>
    private void HandleHotKey(nuint id)
    {
        ActivateScreen(MonitorTopology.ForPointer());
        if (id == FileWindowButton)
        {
            ExpandFiles();
            return;
        }

        Open(ShellPage.Search);
    }

    /// <summary>Routes timer, input and display notifications.</summary>
    /// <param name="window">Source window.</param>
    /// <param name="message">Notification code.</param>
    /// <param name="word">Word argument.</param>
    /// <param name="data">Payload.</param>
    /// <returns>The message result.</returns>
    private nint HandleNotification(nint window, uint message, nuint word, nint data)
    {
        switch (message)
        {
            case 0x0113:
            {
                DispatchTimer(word);
                break;
            }

            case 0x0312:
            {
                HandleHotKey(word);
                break;
            }

            case 0x02B1:
            {
                SessionChanged(word);
                break;
            }

            case 0x031D:
            {
                Capture();
                break;
            }

            case 0x0233:
            {
                Drop((nint)word);
                break;
            }

            case 0x0219:
            {
                DeviceChanged(word);
                break;
            }

            case LayoutMessage:
            {
                Reposition();
                _pendingLayout = false;
                break;
            }

            case 0x031A or 0x007E or 0x02E0 or 0x001A or 0x0218:
            {
                if (message == 0x001A && word == 0)
                {
                    RefreshLocations();
                }

                RequestLayout(message, word);

                break;
            }

            default:
            {
                return CallWindowProc(_previous, window, message, word, data);
            }
        }

        return 0;
    }

    /// <summary>Stops optional work only after returning native access to the user.</summary>
    private void StopObservers()
    {
        CloseExplorers();
        _output?.Dispose();
        CompleteQueries();
        _lifetime.Cancel();
        EndFiles();
        _operation?.Dispose();
        StopPreview();
        _icons.Dispose();
        _sessions?.Dispose();
        _recycleBin?.Dispose();
        _packages?.Dispose();
        _events?.Dispose();
    }
}
