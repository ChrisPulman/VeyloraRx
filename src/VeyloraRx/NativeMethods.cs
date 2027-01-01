// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
[assembly: InternalsVisibleTo("VeyloraRx.Tests")]
[assembly: InternalsVisibleTo("ProfileContent")]

namespace VeyloraRx;

/// <summary>System windowing imports. Handles belong to the creating thread.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>Reads the current screen coordinates as a packed pair of signed integers.</summary>
    /// <param name="point">The packed POINT value.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetCursorPos")]
    internal static partial int GetCursorPos(out long point);

    /// <summary>Sets a single window-manager appearance attribute.</summary>
    /// <param name="window">A shell window.</param>
    /// <param name="attribute">Attribute identifier.</param>
    /// <param name="value">Color or appearance switch.</param>
    /// <param name="size">Argument size.</param>
    /// <returns>The compositor status code.</returns>
    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmSetWindowAttribute(nint window, uint attribute, in uint value, uint size);

    /// <summary>Asks Windows to choose an application for a single file.</summary>
    /// <param name="owner">Owning browser window.</param>
    /// <param name="request">Pointer to OPENASINFO for the duration of the call.</param>
    /// <returns>The shell HRESULT.</returns>
    [LibraryImport("shell32.dll", EntryPoint = "SHOpenWithDialog")]
    internal static partial int OpenWithDialog(nint owner, nint request);

    /// <summary>Opens a user-selected target through its registered association.</summary>
    /// <param name="request">SHELLEXECUTEINFOW with the target and error UI policy.</param>
    /// <returns>Nonzero when the shell accepted the operation.</returns>
    [LibraryImport("shell32.dll", EntryPoint = "ShellExecuteExW", SetLastError = true)]
    internal static partial int ShellExecuteEx(void* request);

    /// <summary>Notifies the other UI thread without delaying the recovery guard.</summary>
    /// <param name="window">Existing main bar.</param>
    /// <param name="message">Application message.</param>
    /// <param name="word">First parameter.</param>
    /// <param name="data">Second parameter.</param>
    /// <returns>Nonzero when Windows accepted the notification.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SendNotifyMessageW")]
    internal static partial int SendNotifyMessage(nint window, uint message, nuint word, nint data);

    /// <summary>Begins updating the invalid area of a shell surface.</summary>
    /// <param name="window">The window.</param>
    /// <param name="paint">The paint.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll")]
    internal static partial nint BeginPaint(nint window, byte* paint);

    /// <summary>Releases the temporary device context.</summary>
    /// <param name="window">The window.</param>
    /// <param name="paint">The paint.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int EndPaint(nint window, byte* paint);

    /// <summary>Locates the existing shell instance in this session.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="title">The title.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint FindWindow(string kind, string title);

    /// <summary>Calls user32!CreateWindowExW on the owning desktop thread.</summary>
    /// <param name="extendedStyle">The extended style.</param>
    /// <param name="className">The class name.</param>
    /// <param name="text">The text.</param>
    /// <param name="style">The style.</param>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="parent">The parent.</param>
    /// <param name="menu">The menu.</param>
    /// <param name="instance">The instance.</param>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint CreateWindowEx(uint extendedStyle, string className, string text, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint parameter);

    /// <summary>Calls user32!SetWindowLongPtrW on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="index">The index.</param>
    /// <param name="value">The value.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    internal static partial nint SetWindowLongPtr(nint window, int index, nint value);

    /// <summary>Calls user32!CallWindowProcW on the owning desktop thread.</summary>
    /// <param name="previous">The previous.</param>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    /// <param name="data">The data.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "CallWindowProcW")]
    internal static partial nint CallWindowProc(nint previous, nint window, uint message, nuint word, nint data);

    /// <summary>Calls user32!GetMessageW on the owning desktop thread.</summary>
    /// <param name="message">The message.</param>
    /// <param name="window">The window.</param>
    /// <param name="first">The first.</param>
    /// <param name="last">The last.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    internal static partial int GetMessage(out NativeMessage message, nint window, uint first, uint last);

    /// <summary>Calls user32!TranslateMessage on the owning desktop thread.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "TranslateMessage")]
    internal static partial int TranslateMessage(in NativeMessage message);

    /// <summary>Calls user32!DispatchMessageW on the owning desktop thread.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    internal static partial nint DispatchMessage(in NativeMessage message);

    /// <summary>Calls user32!IsDialogMessageW on the owning desktop thread.</summary>
    /// <param name="dialog">The dialog.</param>
    /// <param name="message">The message.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "IsDialogMessageW")]
    internal static partial int IsDialogMessage(nint dialog, ref NativeMessage message);

    /// <summary>Calls user32!PostQuitMessage on the owning desktop thread.</summary>
    /// <param name="code">The code.</param>
    [LibraryImport("user32.dll", EntryPoint = "PostQuitMessage")]
    internal static partial void PostQuitMessage(int code);

    /// <summary>Calls user32!PostMessageW on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    /// <param name="data">The data.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    internal static partial int PostMessage(nint window, uint message, nuint word, nint data);

    /// <summary>Calls user32!SendMessageW on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    /// <param name="data">The data.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    internal static partial nint SendMessage(nint window, uint message, nuint word, nint data);

    /// <summary>Calls user32!SendMessageW on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    /// <param name="data">The data.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint SendText(nint window, uint message, nuint word, string data);

    /// <summary>Calls user32!ShowWindow on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="command">The command.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "ShowWindow")]
    internal static partial int ShowWindow(nint window, int command);

    /// <summary>Calls user32!DestroyWindow on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "DestroyWindow")]
    internal static partial int DestroyWindow(nint window);

    /// <summary>Calls user32!SetWindowPos on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="after">The after.</param>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="flags">The flags.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SetWindowPos")]
    internal static partial int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>Calls user32!SetWindowTextW on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="text">The text.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int SetWindowText(nint window, string text);

    /// <summary>Calls user32!GetWindowTextW on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="text">The text.</param>
    /// <param name="capacity">The capacity.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetWindowText(nint window, char* text, int capacity);

    /// <summary>Calls user32!GetDlgCtrlID on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetDlgCtrlID")]
    internal static partial int GetDlgCtrlID(nint window);

    /// <summary>Calls user32!GetDlgItem on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetDlgItem")]
    internal static partial nint GetDlgItem(nint window, int identifier);

    /// <summary>Calls user32!SetFocus on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SetFocus")]
    internal static partial nint SetFocus(nint window);

    /// <summary>Calls user32!GetFocus on the owning desktop thread.</summary>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetFocus")]
    internal static partial nint GetFocus();

    /// <summary>Calls user32!SetForegroundWindow on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SetForegroundWindow")]
    internal static partial int SetForegroundWindow(nint window);

    /// <summary>Calls user32!GetForegroundWindow on the owning desktop thread.</summary>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    internal static partial nint GetForegroundWindow();

    /// <summary>Calls user32!GetSystemMetrics on the owning desktop thread.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetSystemMetrics")]
    internal static partial int GetSystemMetrics(int index);

    /// <summary>Calls user32!GetDpiForWindow on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetDpiForWindow")]
    internal static partial uint GetDpiForWindow(nint window);

    /// <summary>Calls user32!InvalidateRect on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="region">The region.</param>
    /// <param name="erase">The erase.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "InvalidateRect")]
    internal static partial int InvalidateRect(nint window, nint region, int erase);

    /// <summary>Reports existing UI damage before an icon-only invalidation.</summary>
    /// <param name="window">Target native control.</param>
    /// <param name="bounds">Optional rectangle pointer.</param>
    /// <param name="erase">Whether to erase the background.</param>
    /// <returns>Nonzero for an outstanding ordinary paint.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int GetUpdateRect(nint window, nint bounds, int erase);

    /// <summary>Calls user32!UpdateWindow on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "UpdateWindow")]
    internal static partial int UpdateWindow(nint window);

    /// <summary>Calls user32!FillRect on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="brush">The brush.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "FillRect")]
    internal static partial int FillRect(nint dc, in NativeRect rectangle, nint brush);

    /// <summary>Calls user32!DrawTextW on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="text">The text.</param>
    /// <param name="length">The length.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="format">The format.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "DrawTextW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int DrawText(nint dc, string text, int length, ref NativeRect rectangle, uint format);

    /// <summary>Calls user32!DrawIconEx on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <param name="icon">The icon.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="step">The step.</param>
    /// <param name="brush">The brush.</param>
    /// <param name="flags">The flags.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "DrawIconEx")]
    internal static partial int DrawIconEx(nint dc, int x, int y, nint icon, int width, int height, uint step, nint brush, uint flags);

    /// <summary>Calls user32!DrawIconEx on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <param name="icon">The icon.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="step">The step.</param>
    /// <param name="brush">The brush.</param>
    /// <param name="flags">The flags.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "DrawIconEx")]
    internal static partial int DrawApplicationIcon(nint dc, int x, int y, Windows.ApplicationIcon icon, int width, int height, uint step, nint brush, uint flags);

    /// <summary>Calls user32!LoadIconW on the owning desktop thread.</summary>
    /// <param name="instance">The instance.</param>
    /// <param name="resource">The resource.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "LoadIconW")]
    internal static partial nint LoadIcon(nint instance, nint resource);

    /// <summary>Calls user32!SetTimer on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="id">The id.</param>
    /// <param name="interval">The interval.</param>
    /// <param name="callback">The callback.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SetTimer")]
    internal static partial nuint SetTimer(nint window, nuint id, uint interval, nint callback);

    /// <summary>Calls user32!KillTimer on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="id">The id.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "KillTimer")]
    internal static partial int KillTimer(nint window, nuint id);

    /// <summary>Calls user32!RegisterHotKey on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="id">The id.</param>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="key">The key.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "RegisterHotKey")]
    internal static partial int RegisterHotKey(nint window, int id, uint modifiers, uint key);

    /// <summary>Calls user32!UnregisterHotKey on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="id">The id.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "UnregisterHotKey")]
    internal static partial int UnregisterHotKey(nint window, int id);

    /// <summary>Calls user32!AddClipboardFormatListener on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "AddClipboardFormatListener")]
    internal static partial int AddClipboardFormatListener(nint window);

    /// <summary>Calls user32!RemoveClipboardFormatListener on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "RemoveClipboardFormatListener")]
    internal static partial int RemoveClipboardFormatListener(nint window);

    /// <summary>Calls user32!GetClientRect on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetClientRect")]
    internal static partial int GetClientRect(nint window, out NativeRect rectangle);

    /// <summary>Calls user32!GetWindowRect on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetWindowRect")]
    internal static partial int GetWindowRect(nint window, out NativeRect rectangle);

    /// <summary>Reads the user's vertical scrolling preference.</summary>
    /// <param name="action">Wheel setting request.</param>
    /// <param name="parameter">Reserved by Windows.</param>
    /// <param name="lines">Lines per notch or the page scrolling sentinel.</param>
    /// <param name="flags">Reserved by Windows.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    internal static partial int ReadWheelSetting(uint action, uint parameter, out uint lines, uint flags);

    /// <summary>Calls user32!GetParent on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetParent")]
    internal static partial nint GetParent(nint window);

    /// <summary>Calls user32!IsWindowVisible on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "IsWindowVisible")]
    internal static partial int IsWindowVisible(nint window);

    /// <summary>Calls user32!IsChild on the owning desktop thread.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="child">The child.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "IsChild")]
    internal static partial int IsChild(nint parent, nint child);

    /// <summary>Calls user32!GetKeyState on the owning desktop thread.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll", EntryPoint = "GetKeyState")]
    internal static partial short GetKeyState(int key);

    /// <summary>Calls gdi32!CreateFontW on the owning desktop thread.</summary>
    /// <param name="height">The height.</param>
    /// <param name="width">The width.</param>
    /// <param name="escape">The escape.</param>
    /// <param name="orientation">The orientation.</param>
    /// <param name="weight">The weight.</param>
    /// <param name="italic">The italic.</param>
    /// <param name="underline">The underline.</param>
    /// <param name="strikeOut">The strike out.</param>
    /// <param name="characterSet">The character set.</param>
    /// <param name="outputPrecision">The output precision.</param>
    /// <param name="clip">The clip.</param>
    /// <param name="quality">The quality.</param>
    /// <param name="pitch">The pitch.</param>
    /// <param name="face">The face.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint CreateFont(int height, int width, int escape, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint characterSet,
        uint outputPrecision, uint clip, uint quality, uint pitch, string face);

    /// <summary>Calls gdi32!CreateSolidBrush on the owning desktop thread.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll", EntryPoint = "CreateSolidBrush")]
    internal static partial nint CreateSolidBrush(uint color);

    /// <summary>Calls gdi32!DeleteObject on the owning desktop thread.</summary>
    /// <param name="handle">The handle.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll", EntryPoint = "DeleteObject")]
    internal static partial int DeleteObject(nint handle);

    /// <summary>Calls gdi32!SelectObject on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="handle">The handle.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll", EntryPoint = "SelectObject")]
    internal static partial nint SelectObject(nint dc, nint handle);

    /// <summary>Calls gdi32!SetBkColor on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="color">The color.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll", EntryPoint = "SetBkColor")]
    internal static partial uint SetBkColor(nint dc, uint color);

    /// <summary>Calls gdi32!SetTextColor on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="color">The color.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll", EntryPoint = "SetTextColor")]
    internal static partial uint SetTextColor(nint dc, uint color);

    /// <summary>Calls gdi32!SetBkMode on the owning desktop thread.</summary>
    /// <param name="dc">The dc.</param>
    /// <param name="mode">The mode.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll", EntryPoint = "SetBkMode")]
    internal static partial int SetBkMode(nint dc, int mode);

    /// <summary>Calls shell32!DragAcceptFiles on the owning desktop thread.</summary>
    /// <param name="window">The window.</param>
    /// <param name="accept">The accept.</param>
    [LibraryImport("shell32.dll", EntryPoint = "DragAcceptFiles")]
    internal static partial void DragAcceptFiles(nint window, int accept);

    /// <summary>Reads a drop point in receiving window client coordinates.</summary>
    /// <param name="drop">Borrowed file drop.</param>
    /// <param name="point">Packed signed POINT coordinates.</param>
    /// <returns>Nonzero for a client area drop.</returns>
    [LibraryImport("shell32.dll")]
    internal static partial int DragQueryPoint(nint drop, out long point);

    /// <summary>Maps one physical point between two window client areas.</summary>
    /// <param name="from">Source window.</param>
    /// <param name="to">Destination window.</param>
    /// <param name="point">Packed signed POINT coordinates.</param>
    /// <param name="count">Number of points to map.</param>
    /// <returns>The packed translation.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int MapWindowPoints(nint from, nint to, ref long point, uint count);

    /// <summary>Calls shell32!DragQueryFileW on the owning desktop thread.</summary>
    /// <param name="drop">The drop.</param>
    /// <param name="index">The index.</param>
    /// <param name="file">The file.</param>
    /// <param name="capacity">The capacity.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("shell32.dll", EntryPoint = "DragQueryFileW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint DragQueryFile(nint drop, uint index, char* file, uint capacity);

    /// <summary>Calls shell32!DragFinish on the owning desktop thread.</summary>
    /// <param name="drop">The drop.</param>
    [LibraryImport("shell32.dll", EntryPoint = "DragFinish")]
    internal static partial void DragFinish(nint drop);

    /// <summary>Calls kernel32!GetModuleHandleW on the owning desktop thread.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    internal static partial nint GetModuleHandle(nint name);

    /// <summary>Calls user32!IsZoomed for the current desktop.</summary>
    /// <param name="window">Native window argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int IsZoomed(nint window);

    /// <summary>Calls user32!EnableWindow for the current desktop.</summary>
    /// <param name="window">Native window argument.</param>
    /// <param name="enabled">Native enabled argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int EnableWindow(nint window, int enabled);

    /// <summary>Calls gdi32!RoundRect for the current desktop.</summary>
    /// <param name="dc">Native dc argument.</param>
    /// <param name="left">Native left argument.</param>
    /// <param name="top">Native top argument.</param>
    /// <param name="right">Native right argument.</param>
    /// <param name="bottom">Native bottom argument.</param>
    /// <param name="width">Native width argument.</param>
    /// <param name="height">Native height argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial int RoundRect(nint dc, int left, int top, int right, int bottom, int width, int height);

    /// <summary>Calls gdi32!SetDCBrushColor for the current desktop.</summary>
    /// <param name="dc">Native dc argument.</param>
    /// <param name="color">Native color argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial uint SetDCBrushColor(nint dc, uint color);

    /// <summary>Calls gdi32!SetDCPenColor for the current desktop.</summary>
    /// <param name="dc">Native dc argument.</param>
    /// <param name="color">Native color argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial uint SetDCPenColor(nint dc, uint color);

    /// <summary>Calls gdi32!GetStockObject for the current desktop.</summary>
    /// <param name="index">Native index argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial nint GetStockObject(int index);

    /// <summary>Calls gdi32!CreateCompatibleDC for the current desktop.</summary>
    /// <param name="dc">Native dc argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial nint CreateCompatibleDC(nint dc);

    /// <summary>Calls gdi32!CreateCompatibleBitmap for the current desktop.</summary>
    /// <param name="dc">Native dc argument.</param>
    /// <param name="width">Native width argument.</param>
    /// <param name="height">Native height argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial nint CreateCompatibleBitmap(nint dc, int width, int height);

    /// <summary>Calls gdi32!DeleteDC for the current desktop.</summary>
    /// <param name="dc">Native dc argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial int DeleteDC(nint dc);

    /// <summary>Calls gdi32!BitBlt for the current desktop.</summary>
    /// <param name="dc">Native dc argument.</param>
    /// <param name="x">Native x argument.</param>
    /// <param name="y">Native y argument.</param>
    /// <param name="width">Native width argument.</param>
    /// <param name="height">Native height argument.</param>
    /// <param name="source">Native source argument.</param>
    /// <param name="startX">Native startX argument.</param>
    /// <param name="startY">Native startY argument.</param>
    /// <param name="operation">Native operation argument.</param>
    /// <returns>The native result.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial int BitBlt(nint dc, int x, int y, int width, int height, nint source, int startX, int startY, uint operation);

    /// <summary>Creates an owned region with rounded corners.</summary>
    /// <param name="left">Left edge.</param>
    /// <param name="top">Top edge.</param>
    /// <param name="right">Exclusive right edge.</param>
    /// <param name="bottom">Exclusive bottom edge.</param>
    /// <param name="width">Ellipse width.</param>
    /// <param name="height">Ellipse height.</param>
    /// <returns>The owned region or zero.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial nint CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

    /// <summary>Applies a window region, transferring ownership on success.</summary>
    /// <param name="window">Target window.</param>
    /// <param name="region">New region or zero.</param>
    /// <param name="redraw">Request repaint.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("user32.dll")]
    internal static partial int SetWindowRgn(nint window, nint region, int redraw);

    /// <summary>Combines two input regions into one existing region.</summary>
    /// <param name="target">Destination region.</param>
    /// <param name="first">First input.</param>
    /// <param name="second">Second input.</param>
    /// <param name="mode">Region combination mode.</param>
    /// <returns>The region complexity or zero on failure.</returns>
    [LibraryImport("gdi32.dll")]
    internal static partial int CombineRgn(nint target, nint first, nint second, int mode);
}
