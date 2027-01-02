// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Events;

/// <summary>Receives changes from a single virtual Shell folder.</summary>
/// <remarks>
/// Construct, consume messages, and dispose on the destination window's COM-initialized thread.
/// The thread must run a Windows message loop. Shell notifications may be coalesced; the host
/// should debounce successful <see cref="Consume"/> calls before refreshing its inventory.
/// Registration failure is nonfatal and leaves <see cref="IsRegistered"/> false.
/// </remarks>
[DebuggerDisplay("Registered = {IsRegistered}")]
public sealed partial class PackageEvents : IDisposable
{
    /// <summary>The virtual Applications folder.</summary>
    private static readonly Guid AppsFolder = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");

    /// <summary>The current user's virtual Recycle Bin.</summary>
    private static readonly Guid RecycleBin = new("b7534046-3ecb-4c18-be4e-64cd4cb7d6ac");

    /// <summary>The native operations.</summary>
    private readonly IPackageEventNative _native;

    /// <summary>The Shell notification registration.</summary>
    private uint _registration;

    /// <summary>Initializes a new instance of the <see cref="PackageEvents"/> class.</summary>
    /// <param name="window">The existing window receiving Shell notification messages.</param>
    /// <param name="message">The application-defined message reserved for this registration.</param>
    public PackageEvents(nint window, uint message)
        : this(window, message, NativeMethods.Instance)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PackageEvents"/> class with native operations.</summary>
    /// <param name="window">The destination window.</param>
    /// <param name="message">The notification message.</param>
    /// <param name="native">The native operations.</param>
    internal PackageEvents(nint window, uint message, IPackageEventNative native)
        : this(window, message, native, AppsFolder)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PackageEvents"/> class for a virtual folder.</summary>
    /// <param name="window">Destination window.</param>
    /// <param name="message">Dedicated notification message.</param>
    /// <param name="native">Shell operations.</param>
    /// <param name="id">Known folder identifier.</param>
    private PackageEvents(nint window, uint message, IPackageEventNative native, in Guid id)
    {
        ArgumentOutOfRangeException.ThrowIfZero(window);
        _native = native;
        var result = native.GetFolder(in id, out var folder);
        try
        {
            if (result >= 0 && folder != 0)
            {
                _registration = native.Register(window, message, folder);
            }
        }
        finally
        {
            native.Free(folder);
        }
    }

    /// <summary>Gets whether Shell notification registration succeeded and has not been disposed.</summary>
    public bool IsRegistered => Volatile.Read(ref _registration) != 0;

    /// <summary>Watches the session Recycle Bin without enumerating its contents.</summary>
    /// <param name="window">Destination window.</param>
    /// <param name="message">Dedicated notification message.</param>
    /// <returns>One registration owned by the desktop thread.</returns>
    public static PackageEvents WatchRecycleBin(nint window, uint message) =>
        new(window, message, NativeMethods.Instance, RecycleBin);

    /// <summary>Consumes and releases the shared notification supplied with the registered message.</summary>
    /// <param name="word">The notification message's unmodified wParam.</param>
    /// <param name="data">The notification message's unmodified lParam.</param>
    /// <returns>Whether the host should schedule a refresh.</returns>
    /// <remarks>Call only for this registration's message, including messages queued before disposal.</remarks>
    public bool Consume(nuint word, nint data)
    {
        var notification = _native.Lock(word, data, out var events);
        if (notification == 0)
        {
            return false;
        }

        try
        {
            return IsRegistered && events != 0;
        }
        finally
        {
            _native.Unlock(notification);
        }
    }

    /// <summary>Stops notification delivery. Repeated calls have no effect.</summary>
    public void Dispose()
    {
        var registration = Interlocked.Exchange(ref _registration, 0);
        if (registration != 0)
        {
            _native.Deregister(registration);
        }
    }

    /// <summary>Direct, Native AOT-compatible Shell entry points.</summary>
    internal sealed partial class NativeMethods : IPackageEventNative
    {
        /// <summary>Gets the shared native implementation.</summary>
        internal static NativeMethods Instance { get; } = new();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetFolder(in Guid id, out nint folder) => SHGetKnownFolderIDList(in id, 0, 0, out folder);

        /// <inheritdoc/>
        public unsafe uint Register(nint window, uint message, nint folder)
        {
            // SHChangeNotifyEntry is a PIDL followed by a BOOL, padded to pointer alignment.
            // A second native word stores TRUE and the required zero padding on 64-bit Windows.
            nint* entry = stackalloc nint[2] { folder, 1 };
            return SHChangeNotifyRegister(window, 0x8002, 0x7FFFFFFF, message, 1, (nint)entry);
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Free(nint folder) => Marshal.FreeCoTaskMem(folder);

        /// <inheritdoc/>
        public void Deregister(uint registration) => _ = SHChangeNotifyDeregister(registration);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public nint Lock(nuint word, nint data, out int events) =>
            SHChangeNotification_Lock((nint)word, unchecked((uint)data), out _, out events);

        /// <inheritdoc/>
        public void Unlock(nint notification) => _ = SHChangeNotification_Unlock(notification);

        /// <summary>Retrieves an allocated known-folder identifier list.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll")]
        private static partial int SHGetKnownFolderIDList(in Guid folder, uint flags, nint token, out nint identifierList);

        /// <summary>Registers a window for Shell change notifications using shared-memory delivery.</summary>
        /// <param name="window">The destination window.</param>
        /// <param name="sources">The notification source flags.</param>
        /// <param name="events">The event mask.</param>
        /// <param name="message">The destination message.</param>
        /// <param name="entryCount">The number of folder entries.</param>
        /// <param name="entry">The native entry array.</param>
        /// <returns>The registration identifier.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll")]
        private static partial uint SHChangeNotifyRegister(nint window, int sources, int events, uint message, int entryCount, nint entry);

        /// <summary>Removes a Shell change registration.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SHChangeNotifyDeregister(uint registration);

        /// <summary>Locks the notification's shared memory without copying its identifier lists.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll")]
        private static partial nint SHChangeNotification_Lock(nint change, uint processId, out nint identifierLists, out int events);

        /// <summary>Releases a notification's shared memory.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SHChangeNotification_Unlock(nint notification);
    }
}
