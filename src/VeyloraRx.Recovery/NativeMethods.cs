// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace VeyloraRx.Recovery;

/// <summary>Approved recovery bindings.</summary>
internal static partial class NativeMethods
{
    /// <summary>Names the allowlisted secondary Explorer taskbar class.</summary>
    private const string SecondaryTaskbarClass = "Shell_SecondaryTrayWnd";

    /// <summary>Caches discovery binding without per-call lazy delegate branches.</summary>
    private static readonly Func<nint, nint, string, string?, nint> FindWindows = FindWindowEx;

    /// <summary>Caches the exact taskbar validator.</summary>
    private static readonly Func<nint, bool> VerifyTaskbar = IsExplorerTaskbar;

    /// <summary>Caches native visibility observation.</summary>
    private static readonly Func<nint, bool> ReadVisibility = IsWindowVisible;

    /// <summary>Caches guarded visibility restoration.</summary>
    private static readonly Func<nint, bool, bool> SetVisibility = SetTaskbarVisibility;

    /// <summary>Caches the asynchronous visibility binding.</summary>
    private static readonly Func<nint, int, bool> ShowOwnedWindow = ShowWindow;

    /// <summary>Caches the bounded native-operation delay.</summary>
    private static readonly Action<int> Delay = Thread.Sleep;

    /// <summary>Caches exact process-image verification.</summary>
    private static readonly Func<uint, bool> VerifyImage = IsExplorerProcess;

    /// <summary>Caches read-only process handle acquisition.</summary>
    private static readonly Func<uint, bool, uint, SafeProcessHandle> OpenQueryProcess = OpenProcess;

    /// <summary>Roots the explicit unsafe window-class ABI delegate behind a bounded managed boundary.</summary>
    private static readonly unsafe WindowClassQuery ClassQuery = GetClassName;

    /// <summary>Roots the explicit unsafe ABI delegate behind the managed process-query boundary.</summary>
    private static readonly unsafe ProcessImageQuery ImageQuery = QueryFullProcessImageName;

    /// <summary>Expected image for the Windows session shell.</summary>
    private static readonly string ExplorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    /// <summary>FindTaskbars recovery operation.</summary>
    /// <param name="visibleOnly">Whether only originally visible taskbars should be captured.</param>
    /// <returns>The native operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static nint[] FindTaskbars(bool visibleOnly = true) => FindTaskbars(visibleOnly, FindWindows, VerifyTaskbar, ReadVisibility);

    /// <summary>Applies taskbar discovery through replaceable native boundaries.</summary>
    /// <param name="visibleOnly">The visibleOnly native boundary.</param>
    /// <param name="find">The find native boundary.</param>
    /// <param name="verify">The verify native boundary.</param>
    /// <param name="visible">The visible native boundary.</param>
    /// <returns>The verified operation result.</returns>
    internal static nint[] FindTaskbars(bool visibleOnly, Func<nint, nint, string, string?, nint> find, Func<nint, bool> verify, Func<nint, bool> visible)
    {
        var windows = new List<nint>();
        Add("Shell_TrayWnd");
        Add(SecondaryTaskbarClass);
        return [.. windows];

        void Add(string className)
        {
            nint previous = 0;
            while ((previous = find(0, previous, className, null)) != 0)
            {
                if (verify(previous) && (!visibleOnly || visible(previous)))
                {
                    windows.Add(previous);
                }
            }
        }
    }

    /// <summary>GetShellWindow recovery operation.</summary>
    /// <returns>The native operation result.</returns>
    [LibraryImport("user32.dll")]
    internal static partial nint GetShellWindow();

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint FindWindowEx(nint parent, nint after, string className, string? name);

    /// <summary>RestoreTaskbars recovery operation.</summary>
    /// <param name="windows">The windows.</param>
    /// <returns>Whether every surviving owned taskbar is visible.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool RestoreTaskbars(nint[] windows) => RestoreTaskbars(windows, VerifyTaskbar, SetVisibility);

    /// <summary>Applies snapshot restoration through replaceable native boundaries.</summary>
    /// <param name="windows">The windows native boundary.</param>
    /// <param name="verify">The verify native boundary.</param>
    /// <param name="setVisible">The setVisible native boundary.</param>
    /// <returns>The verified operation result.</returns>
    internal static bool RestoreTaskbars(nint[] windows, Func<nint, bool> verify, Func<nint, bool, bool> setVisible)
    {
        var restored = true;
        foreach (var window in windows)
        {
            if (verify(window))
            {
                restored &= setVisible(window, true);
            }
        }

        return restored;
    }

    /// <summary>Changes visibility only after identity validation and checks the resulting state.</summary>
    /// <param name="window">The verified taskbar handle.</param>
    /// <param name="visible">The required visible state.</param>
    /// <returns>Whether the taskbar reached the requested state within the deadline.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SetTaskbarVisibility(nint window, bool visible) => SetTaskbarVisibility(window, visible, VerifyTaskbar, ShowOwnedWindow, ReadVisibility, Delay);

    /// <summary>Applies visibility confirmation through replaceable native boundaries.</summary>
    /// <param name="window">The window native boundary.</param>
    /// <param name="visible">The visible native boundary.</param>
    /// <param name="verify">The verify native boundary.</param>
    /// <param name="show">The show native boundary.</param>
    /// <param name="readVisible">The readVisible native boundary.</param>
    /// <param name="delay">The delay native boundary.</param>
    /// <returns>The verified operation result.</returns>
    internal static bool SetTaskbarVisibility(nint window, bool visible, Func<nint, bool> verify, Func<nint, int, bool> show, Func<nint, bool> readVisible, Action<int> delay)
    {
        if (!verify(window) || !show(window, visible ? RecoveryConstants.ShowWithoutActivation : 0))
        {
            return false;
        }

        for (var attempt = 0; attempt < RecoveryConstants.VisibilityAttempts; attempt++)
        {
            if (readVisible(window) == visible)
            {
                return true;
            }

            delay(RecoveryConstants.PollMilliseconds);
        }

        return false;
    }

    [LibraryImport("user32.dll", EntryPoint = "ShowWindowAsync", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindow(nint window);

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint process);

    /// <summary>Withdraws only a window whose current process identity still matches its owner.</summary>
    /// <param name="window">The borrowed host window.</param>
    /// <param name="process">The verified host process identifier.</param>
    internal static void HideOwnedWindow(nint window, int process)
    {
        _ = GetWindowThreadProcessId(window, out uint owner);
        if (owner == (uint)process)
        {
            _ = ShowWindow(window, 0);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ProcessIdToSessionId(uint process, out uint session);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PeekMessage(out Message message, nint window, uint minimum, uint maximum, uint remove);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(nint window, uint message, nuint wParam, nint lParam);

    /// <summary>Checks whether the UI thread can process a bounded null message.</summary>
    /// <param name="window">The verified shell host window.</param>
    /// <returns>Whether Windows completed the probe.</returns>
    internal static bool Responds(nint window)
    {
        const uint AbortIfHung = 2;
        const uint DeadlineMilliseconds = 300;
        return SendMessageTimeout(window, 0, 0, 0, AbortIfHung, DeadlineMilliseconds, 0) != 0;
    }

    /// <summary>Performs a time-limited cross-thread send.</summary>
    /// <param name="window">Target window.</param>
    /// <param name="message">Message to send.</param>
    /// <param name="word">Word argument.</param>
    /// <param name="data">Message argument.</param>
    /// <param name="flags">Delivery options.</param>
    /// <param name="timeout">Time limit in milliseconds.</param>
    /// <param name="result">Optional output address.</param>
    /// <returns>Nonzero for delivery.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    internal static partial nint SendMessageTimeout(nint window, uint message, nuint word, nint data, uint flags, uint timeout, nint result);

    /// <summary>IsExplorerWindow recovery operation.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsExplorerTaskbar(nint window) => IsExplorerTaskbar(window, VerifyImage, ClassQuery);

    /// <summary>Applies Explorer window identity through replaceable native boundaries.</summary>
    /// <param name="window">The window native boundary.</param>
    /// <param name="imageVerifier">The imageVerifier native boundary.</param>
    /// <param name="classQuery">The bounded window-class query.</param>
    /// <returns>The verified operation result.</returns>
    internal static unsafe bool IsExplorerTaskbar(nint window, Func<uint, bool> imageVerifier, WindowClassQuery classQuery)
    {
        _ = GetWindowThreadProcessId(window, out uint process);
        _ = GetWindowThreadProcessId(GetShellWindow(), out uint shellProcess);
        if (process == 0 || process != shellProcess || !imageVerifier(process))
        {
            return false;
        }

        char* buffer = stackalloc char[RecoveryConstants.ClassNameCharacters];
        var length = classQuery(window, buffer, RecoveryConstants.ClassNameCharacters);
        var name = new ReadOnlySpan<char>(buffer, length);
        return name.SequenceEqual("Shell_TrayWnd") || name.SequenceEqual(SecondaryTaskbarClass);
    }

    /// <summary>Distinguishes the allowlisted secondary taskbar class.</summary>
    /// <param name="window">The verified Explorer taskbar.</param>
    /// <returns>Whether the secondary taskbar class is present.</returns>
    internal static unsafe bool IsSecondaryTaskbar(nint window)
    {
        char* buffer = stackalloc char[RecoveryConstants.ClassNameCharacters];
        var length = GetClassName(window, buffer, RecoveryConstants.ClassNameCharacters);
        return new ReadOnlySpan<char>(buffer, length).SequenceEqual(SecondaryTaskbarClass);
    }

    /// <summary>Reads the verified process image path.</summary>
    /// <param name="process">The process handle.</param>
    /// <param name="flags">The path format flags.</param>
    /// <param name="buffer">The caller-owned character buffer.</param>
    /// <param name="length">The buffer capacity and result length.</param>
    /// <returns>Whether the process image path was read.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, char* buffer, ref uint length);

    /// <summary>Reads a native window class without allocating.</summary>
    /// <param name="window">The window.</param>
    /// <param name="buffer">The caller-owned character buffer.</param>
    /// <param name="capacity">The buffer character capacity.</param>
    /// <returns>The number of copied characters.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    internal static unsafe partial int GetClassName(nint window, char* buffer, int capacity);

    /// <summary>Verifies the shell process image against the Windows Explorer executable.</summary>
    /// <param name="process">The process identifier.</param>
    /// <returns>Whether the shell process is the expected Windows executable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsExplorerProcess(uint process) => IsExplorerProcess(process, OpenQueryProcess, ImageQuery);

    /// <summary>Applies Explorer process identity through replaceable native boundaries.</summary>
    /// <param name="process">The process native boundary.</param>
    /// <param name="open">The open native boundary.</param>
    /// <param name="query">The query native boundary.</param>
    /// <returns>The verified operation result.</returns>
    internal static unsafe bool IsExplorerProcess(uint process, Func<uint, bool, uint, SafeProcessHandle> open, ProcessImageQuery query)
    {
        using var handle = open(RecoveryConstants.QueryProcessAccess, false, process);
        if (handle.IsInvalid)
        {
            return false;
        }

        char* buffer = stackalloc char[RecoveryConstants.ImagePathCharacters];
        uint length = RecoveryConstants.ImagePathCharacters;
        if (!query(handle, 0, buffer, ref length))
        {
            return false;
        }

        return new ReadOnlySpan<char>(buffer, (int)length).Equals(ExplorerPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Message recovery operation.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal record struct Message
    {
        /// <summary>Gets or sets Window recovery operation.</summary>
        internal nint Window { get; set; }

        /// <summary>Gets or sets Id recovery operation.</summary>
        internal uint Id { get; set; }

        /// <summary>Gets or sets WParam recovery operation.</summary>
        internal nuint WParam { get; set; }

        /// <summary>Gets or sets LParam recovery operation.</summary>
        internal nint LParam { get; set; }

        /// <summary>Gets or sets Time recovery operation.</summary>
        internal uint Time { get; set; }

        /// <summary>Gets or sets X recovery operation.</summary>
        internal int X { get; set; }

        /// <summary>Gets or sets Y recovery operation.</summary>
        internal int Y { get; set; }

        /// <summary>Gets or sets Private recovery operation.</summary>
        internal uint Private { get; set; }
    }
}
