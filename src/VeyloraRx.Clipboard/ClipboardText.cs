// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace VeyloraRx.Clipboard;

/// <summary>Provides synchronous Unicode clipboard access on the host message thread.</summary>
public static class ClipboardText
{
    /// <summary>An optional asynchronous execution-context accessor for isolated native bindings.</summary>
    internal static readonly AsyncLocal<ClipboardAccessor?> Context = new();

    /// <summary>The Windows accessor.</summary>
    private static readonly ClipboardAccessor Accessor = new(new WindowsClipboardNative());

    /// <summary>Gets the accessor for the current execution context.</summary>
    private static ClipboardAccessor Current => Context.Value ?? Accessor;

    /// <summary>Writes Unicode text to an owned clipboard.</summary>
    /// <param name="owner">A valid owner window.</param>
    /// <param name="text">Text without embedded nulls.</param>
    /// <returns>Whether Windows accepted the text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool WriteText(nint owner, string text) => Current.WriteText(owner, text);

    /// <summary>Copies up to 1,024 file or folder references to the Windows clipboard.</summary>
    /// <param name="owner">A valid clipboard owner.</param>
    /// <param name="files">Fully qualified paths in display order.</param>
    /// <returns>Whether Windows accepted the complete selection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool WriteFiles(nint owner, ReadOnlySpan<string> files) => Current.WriteFiles(owner, files);

    /// <summary>Offers a bounded Unicode file list to a data object without opening the clipboard.</summary>
    /// <param name="data">OLE data object.</param>
    /// <param name="files">Absolute file names.</param>
    /// <param name="offer">Takes ownership of the global memory only on success.</param>
    /// <returns>Whether the object accepted the selection.</returns>
    /// <exception cref="ArgumentNullException">The receiver is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool OfferFiles(nint data, ReadOnlySpan<string> files, Func<nint, nint, bool> offer) =>
        Current.WriteFiles(data, files, offer ?? throw new ArgumentNullException(nameof(offer)));

    /// <summary>Reads file paths without taking ownership of the clipboard.</summary>
    /// <param name="owner">Reader window.</param>
    /// <returns>Validated paths or an empty array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string[] ReadFiles(nint owner) => Current.ReadFiles(owner);

    /// <summary>Decodes a borrowed shell file drop.</summary>
    /// <param name="drop">Handle valid for the duration of this call.</param>
    /// <returns>Validated paths or an empty array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string[] ReadDrop(nint drop) => Current.ReadDrop(drop);

    /// <summary>Reads bounded Unicode text.</summary>
    /// <param name="owner">The reader window, or zero.</param>
    /// <returns>Text, or null when unavailable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string? ReadText(nint owner) => Current.ReadText(owner);

    /// <summary>Reads text while respecting producer history privacy.</summary>
    /// <param name="owner">The reader window.</param>
    /// <returns>Approved text, or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string? ReadForHistory(nint owner) => Current.Read(owner, true);
}
