// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Provides native window operations.</summary>
[System.Diagnostics.DebuggerDisplay("Windows native adapter")]
internal sealed unsafe class NativeWindowSystem : IWindowSystem
{
    /// <summary>Defines the HalfDivisor native value.</summary>
    private const int HalfDivisor = 2;

    /// <summary>Defines the RestoreCommand native value.</summary>
    private const int RestoreCommand = 9;

    /// <summary>Defines the MinimizeCommand native value.</summary>
    private const int MinimizeCommand = 6;

    /// <summary>Defines the OwnerCommand native value.</summary>
    private const int OwnerCommand = 4;

    /// <summary>Defines the ExtendedStyleIndex native value.</summary>
    private const int ExtendedStyleIndex = -20;

    /// <summary>Defines the CloakedAttribute native value.</summary>
    private const int CloakedAttribute = 14;

    /// <summary>Defines the MaximumTitleLength native value.</summary>
    private const int MaximumTitleLength = 4095;

    /// <summary>Defines the TitleCapacity native value.</summary>
    private const int TitleCapacity = 4096;

    /// <summary>Defines the IdentityCapacity native value.</summary>
    private const int IdentityCapacity = 512;

    /// <summary>Defines the ImageCapacity native value.</summary>
    private const int ImageCapacity = 32_768;

    /// <summary>Defines nearest-monitor fallback.</summary>
    private const uint NearestMonitor = 2;

    /// <summary>Defines taskbar application windows.</summary>
    private const nint ApplicationWindowStyle = 0x00040000;

    /// <summary>Defines transient tool windows.</summary>
    private const nint ToolWindowStyle = 0x00000080;

    /// <summary>Calls the native boundary.</summary>
    private readonly IWindowApi _api;

    /// <summary>Retains the latest immutable task values for string reuse.</summary>
    private readonly Dictionary<nint, WindowItem> _previous = [];

    /// <summary>Initializes a new instance of the <see cref="NativeWindowSystem"/> class.</summary>
    /// <param name="api">The native boundary.</param>
    internal NativeWindowSystem(IWindowApi api) => _api = api;

    /// <summary>Gets the native window value.</summary>
    /// <returns>The operation result.</returns>
    public long Foreground => _api.GetForegroundWindow();

    /// <summary>Provides native window operations.</summary>
    /// <param name="excludedWindow">The excludedWindow value.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="InvalidOperationException">Enumeration could not complete.</exception>
    public IReadOnlyList<WindowItem> ReadWindows(nint excludedWindow)
    {
        var result = new List<WindowItem>();
        var state = GCHandle.Alloc(new EnumerationState(this, result, excludedWindow));
        try
        {
            if (_api.EnumWindows(&Collect, GCHandle.ToIntPtr(state)) == 0)
            {
                throw new InvalidOperationException("Windows task enumeration did not complete.");
            }
        }
        finally
        {
            state.Free();
        }

        _previous.Clear();
        foreach (var item in result)
        {
            _previous.Add((nint)item.Handle, item);
        }

        return result;
    }

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    public uint GetProcessId(nint window)
    {
        _ = _api.GetWindowThreadProcessId(window, out var processId);
        return processId;
    }

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    public bool Activate(nint window)
    {
        if (_api.IsIconic(window) != 0)
        {
            _ = _api.ShowWindowAsync(window, RestoreCommand);
        }

        return _api.SetForegroundWindow(window) != 0;
    }

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    public bool Minimize(nint window) => _api.ShowWindowAsync(window, MinimizeCommand) != 0;

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <returns>The operation result.</returns>
    public bool Close(nint window) => _api.PostMessageW(window, 0x0010, 0, 0) != 0;

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="position">The position value.</param>
    /// <returns>The operation result.</returns>
    public bool Snap(nint window, SnapPosition position)
    {
        var monitor = _api.MonitorFromWindow(window, NearestMonitor);
        var info = new NativeMethods.MonitorInfo { Size = (uint)sizeof(NativeMethods.MonitorInfo) };
        if (_api.GetMonitorInfoW(monitor, ref info) == 0)
        {
            return false;
        }

        var area = info.Work;
        var width = area.Right - area.Left;
        var leftWidth = width / HalfDivisor;
        var left = position == SnapPosition.Right ? area.Left + leftWidth : area.Left;
        width = position switch
        {
            SnapPosition.Left => leftWidth,
            SnapPosition.Right => width - leftWidth,
            _ => width,
        };
        _ = _api.ShowWindowAsync(window, RestoreCommand);
        return _api.SetWindowPos(window, 0, left, area.Top, width, area.Bottom - area.Top, 0x0014) != 0;
    }

    /// <summary>Checks captured process lifetime and native thread ownership.</summary>
    /// <param name="item">The captured task.</param>
    /// <returns>Whether available identity components still match.</returns>
    internal bool MatchesIdentity(WindowItem item)
    {
        var thread = _api.GetWindowThreadProcessId((nint)item.Handle, out _);
        return (item.ThreadId == 0 || item.ThreadId == thread)
            && (item.ProcessStartTime == 0 || item.ProcessStartTime == ReadProcessStartTime(item.ProcessId));
    }

    /// <summary>Provides native window operations.</summary>
    /// <param name="window">The window value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <returns>The operation result.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Collect(nint window, nint parameter)
    {
        var context = (EnumerationState)GCHandle.FromIntPtr(parameter).Target!;
        return context.Owner.CollectWindow(window, context);
    }

    /// <summary>Checks a nonempty external task caption.</summary>
    /// <param name="title">The caption.</param>
    /// <param name="processId">The owning process.</param>
    /// <returns>Whether the caption belongs in the catalogue.</returns>
    private static bool HasTaskCaption(ReadOnlySpan<char> title, uint processId) => processId != 0 && processId != (uint)Environment.ProcessId && !title.IsWhiteSpace();

    /// <summary>Reuses an unchanged immutable string from the latest snapshot.</summary>
    /// <param name="text">The current native text.</param>
    /// <param name="previous">The previously captured text.</param>
    /// <returns>The previous string or a newly captured value.</returns>
    private static string ReuseText(ReadOnlySpan<char> text, string? previous) => previous is not null && text.SequenceEqual(previous.AsSpan()) ? previous : new string(text);

    /// <summary>Reads one eligible task into the current snapshot.</summary>
    /// <param name="window">The candidate handle.</param>
    /// <param name="context">The snapshot context.</param>
    /// <returns>One to continue or zero to stop enumeration.</returns>
    private int CollectWindow(nint window, EnumerationState context)
    {
        // No managed exception may cross the native callback boundary.
        try
        {
            if (window == context.ExcludedWindow || !IsTaskWindow(window))
            {
                return 1;
            }

            if (_api.DwmGetWindowAttribute(window, CloakedAttribute, out var cloaked, sizeof(int)) >= 0 && cloaked != 0)
            {
                return 1;
            }

            var length = Math.Min(_api.GetWindowTextLengthW(window), MaximumTitleLength);
            if (length <= 0)
            {
                return 1;
            }

            Span<char> title = stackalloc char[TitleCapacity];
            int copied;
            fixed (char* text = title)
            {
                copied = _api.GetWindowTextW(window, text, title.Length);
            }

            var threadId = _api.GetWindowThreadProcessId(window, out var processId);
            if (!HasTaskCaption(title[..copied], processId))
            {
                return 1;
            }

            _ = _previous.TryGetValue(window, out var previous);
            var (path, identity, creation) = ReadProcessInfo(processId, previous);
            var item = new WindowItem(
                window,
                processId,
                ReuseText(title[..copied], previous?.Title),
                identity.Length == 0 ? path : identity,
                path,
                _api.IsIconic(window) != 0,
                _api.GetForegroundWindow() == window)
            { ProcessStartTime = creation, ThreadId = threadId };
            context.Items.Add(item);
        }
        catch (Exception)
        {
            return 0;
        }

        return 1;
    }

    /// <summary>Checks visible desktop task eligibility.</summary>
    /// <param name="window">The candidate window.</param>
    /// <returns>Whether it is eligible.</returns>
    private bool IsTaskWindow(nint window)
    {
        var style = _api.GetWindowLongPtrW(window, ExtendedStyleIndex);
        var explicitTask = (style & ApplicationWindowStyle) != 0;
        return _api.IsWindowVisible(window) != 0 && window != _api.GetShellWindow() && (explicitTask || (_api.GetWindow(window, OwnerCommand) == 0 && (style & ToolWindowStyle) == 0));
    }

    /// <summary>Reads the process lifetime token without retaining a process handle.</summary>
    /// <param name="processId">The process identifier.</param>
    /// <returns>The creation timestamp, or zero when unavailable.</returns>
    private long ReadProcessStartTime(uint processId)
    {
        var process = _api.OpenProcess(0x1000, 0, processId);
        if (process == 0)
        {
            return 0;
        }

        try
        {
            return _api.GetProcessTimes(process, out var creation, out _, out _, out _) != 0 ? creation : 0;
        }
        finally
        {
            _ = _api.CloseHandle(process);
        }
    }

    /// <summary>Provides native window operations.</summary>
    /// <param name="processId">The processId value.</param>
    /// <param name="previous">The previous task values.</param>
    /// <returns>The operation result.</returns>
    private (string Path, string Identity, long Creation) ReadProcessInfo(uint processId, WindowItem? previous)
    {
        var process = _api.OpenProcess(0x1000, 0, processId);
        if (process == 0)
        {
            return (string.Empty, string.Empty, 0);
        }

        try
        {
            var creation = _api.GetProcessTimes(process, out var started, out _, out _, out _) != 0 ? started : 0;
            return (ReadImage(process, previous?.ExecutablePath), ReadApplicationId(process, previous?.ApplicationId), creation);
        }
        finally
        {
            _ = _api.CloseHandle(process);
        }
    }

    /// <summary>Provides native window operations.</summary>
    /// <param name="process">The open process handle.</param>
    /// <param name="previous">The previous image path.</param>
    /// <returns>The operation result.</returns>
    private string ReadImage(nint process, string? previous)
    {
        Span<char> path = stackalloc char[ImageCapacity];
        var length = (uint)path.Length;
        fixed (char* text = path)
        {
            return _api.QueryFullProcessImageNameW(process, 0, text, ref length) != 0 ? ReuseText(path[..(int)length], previous) : string.Empty;
        }
    }

    /// <summary>Reads a packaged application identity from an open process.</summary>
    /// <param name="process">The open process handle.</param>
    /// <param name="previous">The previous application identity.</param>
    /// <returns>The application identity, or an empty string.</returns>
    private string ReadApplicationId(nint process, string? previous)
    {
        Span<char> identity = stackalloc char[IdentityCapacity];
        var length = (uint)identity.Length;
        fixed (char* text = identity)
        {
            return _api.GetApplicationUserModelId(process, ref length, text) == 0 && length > 1 ? ReuseText(identity[..((int)length - 1)], previous) : string.Empty;
        }
    }
}
