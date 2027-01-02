// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Events.Tests;

/// <summary>Verifies AppsFolder notification registration and ownership.</summary>
public sealed partial class PackageEventsTests
{
    /// <summary>Verifies registration arguments, notification consumption, and idempotent cleanup.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Consume_ReleasesEveryNotification()
    {
        var native = new FakeNative();
        var listener = new PackageEvents(0x2A, 0x8102, native);
        await Assert.That(listener.IsRegistered).IsTrue();
        await Assert.That(native.RegisteredWindow).IsEqualTo(0x2AL);
        await Assert.That(native.RegisteredMessage).IsEqualTo(0x8102U);
        await Assert.That(native.RegisteredFolder).IsEqualTo(0xAL);
        await Assert.That(native.FreedFolder).IsEqualTo(0xAL);

        await Assert.That(listener.Consume(0xC, 0x22)).IsTrue();
        await Assert.That(native.Word).IsEqualTo(0xCUL);
        await Assert.That(native.Data).IsEqualTo(0x22L);
        await Assert.That(native.UnlockCount).IsEqualTo(1);
        native.Events = 0;
        await Assert.That(listener.Consume(0xC, 0x22)).IsFalse();
        await Assert.That(native.UnlockCount).IsEqualTo(0x2);
        native.LockHandle = 0;
        await Assert.That(listener.Consume(0xC, 0x22)).IsFalse();
        await Assert.That(native.UnlockCount).IsEqualTo(0x2);
        native.LockHandle = 0x14;
        native.Events = 1;
        listener.Dispose();
        listener.Dispose();
        await Assert.That(listener.IsRegistered).IsFalse();
        await Assert.That(native.DeregisterCount).IsEqualTo(1);
        await Assert.That(native.Deregistered).IsEqualTo(0x1EU);
        await Assert.That(listener.Consume(0xC, 0x22)).IsFalse();
        await Assert.That(native.UnlockCount).IsEqualTo(0x3);
    }

    /// <summary>Verifies unavailable folders and failed registration remain nonfatal.</summary>
    /// <param name="result">The folder lookup HRESULT.</param>
    /// <param name="folder">The lookup's returned PIDL.</param>
    /// <param name="registration">The registration result.</param>
    /// <param name="attempts">The expected registration attempts.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(-1, 0, 30U, 0)]
    [Arguments(-1, 10, 30U, 0)]
    [Arguments(0, 0, 30U, 0)]
    [Arguments(0, 10, 0U, 1)]
    public async Task Constructor_UnavailableShell_RemainsInactive(int result, int folder, uint registration, int attempts)
    {
        var native = new FakeNative { FolderResult = result, Folder = folder, Registration = registration };
        var listener = new PackageEvents(0x2A, 0x8102, native);
        await Assert.That(listener.IsRegistered).IsFalse();
        await Assert.That(native.RegisterCount).IsEqualTo(attempts);
        await Assert.That(native.FreedFolder).IsEqualTo((long)folder);
        listener.Dispose();
        await Assert.That(native.DeregisterCount).IsEqualTo(0);
    }

    /// <summary>Verifies a null window cannot register a global notification.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Constructor_NullWindow_Throws() =>
        await Assert.That(static () => new PackageEvents(0, 0x8102, new FakeNative())).Throws<ArgumentOutOfRangeException>();

    /// <summary>Verifies a registration exception still releases its folder identifier list.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Constructor_RegistrationThrows_ReleasesFolder()
    {
        var native = new FakeNative { ThrowOnRegister = true };
        await Assert.That(() => new PackageEvents(0x2A, 0x8102, native)).Throws<InvalidOperationException>();
        await Assert.That(native.FreedFolder).IsEqualTo(0xAL);
    }

    /// <summary>Verifies native registration without emitting Shell events or changing installed applications.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task NativeRegistration_UsesAnOwnedMessageWindow()
    {
        var completion = new TaskCompletionSource<(int ComResult, nint Window, bool Registered, nint Notification)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var result = NativeMethods.CoInitializeEx(0, 0x2);
            try
            {
                var window = NativeMethods.CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, -0x3, 0, 0, 0);
                try
                {
                    using var listener = new PackageEvents(window, 0x8102);
                    using var bin = PackageEvents.WatchRecycleBin(window, 0x8103);
                    var native = PackageEvents.NativeMethods.Instance;
                    var notification = native.Lock(0, 0, out _);
                    native.Unlock(0);
                    completion.SetResult((result, window, listener.IsRegistered && bin.IsRegistered, notification));
                }
                finally
                {
                    _ = NativeMethods.DestroyWindow(window);
                }
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
            finally
            {
                NativeMethods.CoUninitialize();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var actual = await completion.Task;
        await Assert.That(actual.ComResult).IsGreaterThanOrEqualTo(0);
        await Assert.That(actual.Window).IsNotEqualTo(0);
        await Assert.That(actual.Registered).IsTrue();
        await Assert.That(actual.Notification).IsEqualTo(0);
    }

    /// <summary>Native helpers scoped to an owned test window.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Initializes COM on the native test thread.</summary>
        /// <param name="reserved">The reserved null parameter.</param>
        /// <param name="apartment">The threading model.</param>
        /// <returns>The initialization HRESULT.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("ole32.dll")]
        internal static partial int CoInitializeEx(nint reserved, uint apartment);

        /// <summary>Balances the native test's COM initialization.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("ole32.dll")]
        internal static partial void CoUninitialize();

        /// <summary>Creates an invisible, owned message-only window.</summary>
        /// <param name="extendedStyle">The extended style.</param>
        /// <param name="className">The built-in window class.</param>
        /// <param name="name">The optional title.</param>
        /// <param name="style">The window style.</param>
        /// <param name="x">The horizontal position.</param>
        /// <param name="y">The vertical position.</param>
        /// <param name="width">The width.</param>
        /// <param name="height">The height.</param>
        /// <param name="parent">The message-only window parent.</param>
        /// <param name="menu">The optional menu.</param>
        /// <param name="instance">The optional instance.</param>
        /// <param name="parameter">The creation parameter.</param>
        /// <returns>The owned window.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint CreateWindowEx(uint extendedStyle, string className, string? name, uint style,
            int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

        /// <summary>Destroys the owned message-only window.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DestroyWindow(nint window);
    }

    /// <summary>Provides deterministic Shell notification results.</summary>
    private sealed class FakeNative : IPackageEventNative
    {
        /// <summary>Gets or sets the folder lookup HRESULT.</summary>
        public int FolderResult { get; init; }

        /// <summary>Gets or sets the returned identifier list.</summary>
        public long Folder { get; init; } = 0xA;

        /// <summary>Gets or sets the returned registration.</summary>
        public uint Registration { get; init; } = 30;

        /// <summary>Gets or sets whether registration throws.</summary>
        public bool ThrowOnRegister { get; init; }

        /// <summary>Gets or sets the notification lock result.</summary>
        public long LockHandle { get; set; } = 0x14;

        /// <summary>Gets or sets the notification event mask.</summary>
        public int Events { get; set; } = 1;

        /// <summary>Gets the registered destination.</summary>
        public long RegisteredWindow { get; private set; }

        /// <summary>Gets the registered message.</summary>
        public uint RegisteredMessage { get; private set; }

        /// <summary>Gets the registered folder.</summary>
        public long RegisteredFolder { get; private set; }

        /// <summary>Gets the freed identifier list.</summary>
        public long FreedFolder { get; private set; }

        /// <summary>Gets the registration attempt count.</summary>
        public int RegisterCount { get; private set; }

        /// <summary>Gets the deregistration count.</summary>
        public int DeregisterCount { get; private set; }

        /// <summary>Gets the removed registration.</summary>
        public uint Deregistered { get; private set; }

        /// <summary>Gets the unlock count.</summary>
        public int UnlockCount { get; private set; }

        /// <summary>Gets the notification word.</summary>
        public ulong Word { get; private set; }

        /// <summary>Gets the notification data.</summary>
        public long Data { get; private set; }

        /// <inheritdoc/>
        public int GetFolder(in Guid id, out nint folder)
        {
            folder = (nint)Folder;
            return FolderResult;
        }

        /// <inheritdoc/>
        public uint Register(nint window, uint message, nint folder)
        {
            RegisterCount++;
            RegisteredWindow = window;
            RegisteredMessage = message;
            RegisteredFolder = folder;
            return ThrowOnRegister ? throw new InvalidOperationException() : Registration;
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Free(nint folder) => FreedFolder = folder;

        /// <inheritdoc/>
        public void Deregister(uint registration)
        {
            Deregistered = registration;
            DeregisterCount++;
        }

        /// <inheritdoc/>
        public nint Lock(nuint word, nint data, out int events)
        {
            Word = word;
            Data = data;
            events = Events;
            return (nint)LockHandle;
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Unlock(nint notification) => UnlockCount++;
    }
}
