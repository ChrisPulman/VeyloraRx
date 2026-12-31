// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TUnit.Assertions;
using TUnit.Core;

namespace VeyloraRx.Clipboard.Tests;

/// <summary>Verifies session privacy without accessing a desktop or clipboard.</summary>
[DebuggerDisplay("Session privacy tests")]
public sealed class SessionPrivacyTests
{
    /// <summary>The owned simulated window.</summary>
    private const int Window = 42;

    /// <summary>The history capacity.</summary>
    private const int Capacity = 2;

    /// <summary>The session lock reason.</summary>
    private const nuint Lock = 7;

    /// <summary>The session unlock reason.</summary>
    private const nuint Unlock = 8;

    /// <summary>The session disconnect reason.</summary>
    private const nuint Disconnect = 3;

    /// <summary>The rejected sample.</summary>
    private const string Blocked = "blocked";

    /// <summary>The simulated session information size.</summary>
    private const int InformationBytes = 20;

    /// <summary>The session-state field offset.</summary>
    private const int StateOffset = 12;

    /// <summary>The flags field offset.</summary>
    private const int FlagsOffset = 16;

    /// <summary>The truncated response mode.</summary>
    private const int Truncated = 2;

    /// <summary>The unsupported level mode.</summary>
    private const int InvalidLevel = 3;

    /// <summary>The inactive session mode.</summary>
    private const int Inactive = 4;

    /// <summary>The locked session mode.</summary>
    private const int Locked = 5;

    /// <summary>The failed query mode.</summary>
    private const int Failed = 6;

    /// <summary>The callback mode, isolated for concurrent tests.</summary>
    private static readonly AsyncLocal<int> QueryMode = new();

    /// <summary>Checks deterministic registration ownership and redaction.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task SessionChangesClearAndGateHistory()
    {
        var history = new ClipboardHistory(Capacity, static _ => "owned test text");
        var native = new FakeSessionNative();
        await Assert.That(history.Capture(0)).IsFalse();
        await Assert.That(history.Add(Blocked)).IsFalse();
        var subscription = new ClipboardSessionNotifications(Window, history, native);
        await Assert.That(subscription.IsRegistered).IsTrue();
        await Assert.That(history.Capture(0)).IsTrue();
        await Assert.That(history.Pin(history.Items[0].Id, true)).IsTrue();
        subscription.HandleSessionChange(Lock);
        await Assert.That(history.Items.Count).IsEqualTo(0);
        await Assert.That(history.Capture(0)).IsFalse();
        subscription.HandleSessionChange(Unlock);
        await Assert.That(history.Capture(0)).IsTrue();
        subscription.HandleSessionChange(Disconnect);
        await Assert.That(history.Items.Count).IsEqualTo(0);
        await Assert.That(history.Add(Blocked)).IsFalse();
        subscription.HandleSessionChange(Unlock);
        await Assert.That(history.Add("approved")).IsTrue();
        subscription.Dispose();
        subscription.Dispose();
        subscription.HandleSessionChange(Unlock);
        await Assert.That(subscription.IsRegistered).IsFalse();
        await Assert.That(history.Items.Count).IsEqualTo(0);
        await Assert.That(history.Capture(0)).IsFalse();
        await Assert.That(native.Unregisters).IsEqualTo(1);
    }

    /// <summary>Lock and unlock or a manual clear can occur while a producer renders text.</summary>
    /// <param name="transition">Whether to simulate a full session transition.</param>
    /// <returns>Assertions on stale and fresh reads.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Capture_PrivacyBoundaryDuringRead_DiscardsStaleText(bool transition)
    {
        Action? onRead = null;
        var history = new ClipboardHistory(Capacity, _ =>
        {
            onRead?.Invoke();
            return Blocked;
        });
        using var subscription = new ClipboardSessionNotifications(Window, history, new FakeSessionNative());
        onRead = () =>
        {
            if (transition)
            {
                subscription.HandleSessionChange(Lock);
                subscription.HandleSessionChange(Unlock);
            }
            else
            {
                history.Clear();
            }
        };
        await Assert.That(history.Capture(0)).IsFalse();
        await Assert.That(history.Items).IsEmpty();
        onRead = null;
        await Assert.That(history.Capture(0)).IsTrue();
    }

    /// <summary>Unlock requires a fresh positive query that survives newer notifications.</summary>
    /// <returns>Assertions on stale unlock, nested lock and final unlock.</returns>
    [Test]
    public async Task Unlock_StaleOrInterrupted_RemainsClosed()
    {
        var history = new ClipboardHistory(Capacity, static _ => Blocked);
        var native = new FakeSessionNative();
        using var subscription = new ClipboardSessionNotifications(Window, history, native);
        await Assert.That(history.Capture(0)).IsTrue();
        native.Unlocked = false;
        subscription.HandleSessionChange(Unlock);
        await Assert.That(history.Items).IsEmpty();
        await Assert.That(history.IsSessionAvailable).IsFalse();
        native.Unlocked = true;
        native.OnQuery = () => subscription.HandleSessionChange(Lock);
        subscription.HandleSessionChange(Unlock);
        await Assert.That(history.Capture(0)).IsFalse();
        native.OnQuery = null;
        subscription.HandleSessionChange(Unlock);
        await Assert.That(history.Capture(0)).IsTrue();
    }

    /// <summary>Checks unavailable registrations never permit retention.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task FailedRegistrationRemainsClosed()
    {
        var history = new ClipboardHistory();
        var native = new FakeSessionNative { Success = false };
        var failed = new ClipboardSessionNotifications(Window, history, native);
        using var invalid = new ClipboardSessionNotifications(0, history, native);
        failed.HandleSessionChange(Unlock);
        await Assert.That(failed.IsRegistered).IsFalse();
        await Assert.That(invalid.IsRegistered).IsFalse();
        await Assert.That(history.Add(Blocked)).IsFalse();
        await Assert.That(native.Registers).IsEqualTo(1);
        failed.Dispose();
        await Assert.That(native.Unregisters).IsEqualTo(0);
        await Assert.That(() => new ClipboardSessionNotifications(0, null!, native)).Throws<ArgumentNullException>();
        using var locked = new ClipboardSessionNotifications(Window, history, new FakeSessionNative { Unlocked = false });
        await Assert.That(locked.IsRegistered).IsTrue();
        await Assert.That(history.Add(Blocked)).IsFalse();
    }

    /// <summary>Exercises the native ABI through owned callbacks only.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task WtsBindingsPassCurrentSessionFlag()
    {
        var native = new WindowsSessionNotificationNative(Resolve);
        await Assert.That(native.Register(Window)).IsTrue();
        await Assert.That(native.Register(0)).IsFalse();
        native.Unregister(Window);
        using var invalid = new ClipboardSessionNotifications(0, new ClipboardHistory());
        await Assert.That(invalid.IsRegistered).IsFalse();
    }

    /// <summary>Checks valid and malformed initial session information with private buffers.</summary>
    /// <param name="mode">The simulated response variant.</param>
    /// <param name="unlocked">The expected privacy decision.</param>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    [Arguments(0, true)]
    [Arguments(1, false)]
    [Arguments(2, false)]
    [Arguments(3, false)]
    [Arguments(4, false)]
    [Arguments(5, false)]
    [Arguments(6, false)]
    public async Task InitialSessionQueryFailsClosed(int mode, bool unlocked)
    {
        QueryMode.Value = mode;
        await Assert.That(new WindowsSessionNotificationNative(Resolve).IsSessionUnlocked()).IsEqualTo(unlocked);
    }

    /// <summary>Resolves test callbacks.</summary>
    /// <param name="name">The native export.</param>
    /// <returns>The callback address.</returns>
    private static unsafe nint Resolve(string name) => name switch
    {
        "WTSRegisterSessionNotification" => (nint)(delegate* unmanaged[Stdcall]<nint, uint, int>)&Register,
        "WTSUnRegisterSessionNotification" => (nint)(delegate* unmanaged[Stdcall]<nint, int>)&Unregister,
        "WTSQuerySessionInformationW" => (nint)(delegate* unmanaged[Stdcall]<nint, uint, int, nint*, uint*, int>)&Query,
        _ => (nint)(delegate* unmanaged[Stdcall]<nint, void>)&Free,
    };

    /// <summary>Returns simulated extended session headers in owned memory.</summary>
    /// <param name="server">The server handle.</param>
    /// <param name="session">The session identifier.</param>
    /// <param name="information">The information class.</param>
    /// <param name="buffer">The returned allocation.</param>
    /// <param name="bytes">The returned size.</param>
    /// <returns>The simulated status.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe int Query(nint server, uint session, int information, nint* buffer, uint* bytes)
    {
        var mode = QueryMode.Value;
        *buffer = mode == 1 ? 0 : Marshal.AllocHGlobal(InformationBytes);
        *bytes = mode == Truncated ? 0U : InformationBytes;
        if (*buffer != 0)
        {
            Marshal.WriteInt32(*buffer, mode == InvalidLevel ? 0 : 1);
            Marshal.WriteInt32(*buffer, StateOffset, mode == Inactive ? 1 : 0);
            Marshal.WriteInt32(*buffer, FlagsOffset, mode == Locked ? 0 : 1);
        }

        return mode == Failed ? 0 : 1;
    }

    /// <summary>Releases only the callback's allocation.</summary>
    /// <param name="buffer">The owned allocation.</param>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Free(nint buffer) => Marshal.FreeHGlobal(buffer);

    /// <summary>Checks registration arguments.</summary>
    /// <param name="window">The window argument.</param>
    /// <param name="flags">The notification scope.</param>
    /// <returns>Simulated success.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Register(nint window, uint flags) => window == Window && flags == 0 ? 1 : 0;

    /// <summary>Checks the unregistration ABI.</summary>
    /// <param name="window">The window argument.</param>
    /// <returns>Simulated success.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Unregister(nint window) => (int)window;

    /// <summary>Records simulated registration ownership.</summary>
    [DebuggerDisplay("Registers={Registers} Unregisters={Unregisters}")]
    private sealed class FakeSessionNative : ISessionNotificationNative
    {
        /// <summary>Gets or sets a value indicating whether registration succeeds.</summary>
        internal bool Success { get; set; } = true;

        /// <summary>Gets or sets a value indicating whether the session starts unlocked.</summary>
        internal bool Unlocked { get; set; } = true;

        /// <summary>Gets or sets a simulated session change during a query.</summary>
        internal Action? OnQuery { get; set; }

        /// <summary>Gets the registration count.</summary>
        internal int Registers { get; private set; }

        /// <summary>Gets the unregistration count.</summary>
        internal int Unregisters { get; private set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsSessionUnlocked()
        {
            OnQuery?.Invoke();
            return Unlocked;
        }

        /// <inheritdoc/>
        public bool Register(nint window)
        {
            Registers++;
            return Success;
        }

        /// <inheritdoc/>
        public void Unregister(nint window) => Unregisters++;
    }
}
