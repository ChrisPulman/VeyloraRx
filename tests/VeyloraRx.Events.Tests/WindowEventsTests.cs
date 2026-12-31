// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace VeyloraRx.Events.Tests;

/// <summary>Tests window event delivery.</summary>
public class WindowEventsTests
{
    /// <summary>The destination window.</summary>
    private const int Host = 42;

    /// <summary>The foreground event.</summary>
    private const uint Foreground = 3;

    /// <summary>Delivers every lifetime boundary even while a refresh is pending.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TracksLifetimesBeforeCoalescing()
    {
        var native = new FakeNative();
        var changes = new List<nint>();
        using var listener = new WindowEvents(Host, 0x8100, native) { LifetimeChanged = changes.Add };
        native.Emit(Foreground);
        native.Emit(0x8001, Host);
        native.Emit(0x8000, Host);
        native.Emit(0x8001, Host, childId: 1);
        native.Emit(0x800C, Host);
        await Assert.That(changes is [Host, Host]).IsTrue();
        await Assert.That(native.Posts).IsEqualTo(1);
    }

    /// <summary>Verifies filtering, coalescing, acknowledgement, and retry.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task CoalescesEvents()
    {
        var native = new FakeNative();
        var listener = new WindowEvents(Host, 0x8100, native);
        await Assert.That(listener.IsListening).IsTrue();
        await Assert.That(native.HookCount).IsEqualTo(0x3);
        native.Emit(0x8004);
        native.Emit(0x10000);
        native.Emit(Foreground, window: 0);
        native.Emit(Foreground, objectId: 1);
        native.Emit(Foreground, childId: 1);
        await Assert.That(native.Posts).IsEqualTo(0);
        native.Emit(Foreground);
        native.Emit(0x8000);
        await Assert.That(native.Posts).IsEqualTo(1);
        listener.Acknowledge();
        native.PostResult = false;
        native.Emit(0x8001);
        native.PostResult = true;
        native.Emit(0x800C);
        await Assert.That(native.Posts).IsEqualTo(0x3);
        await Assert.That(native.DestinationMatches).IsTrue();
        listener.Acknowledge();
        native.Emit(0x16);
        listener.Acknowledge();
        native.Emit(0x17);
        listener.Acknowledge();
        native.Emit(0x8002);
        listener.Acknowledge();
        native.Emit(0x8003);
        await Assert.That(native.Posts).IsEqualTo(0x7);
        listener.Dispose();
        listener.Dispose();
        native.Emit(Foreground);
        await Assert.That(native.Posts).IsEqualTo(0x7);
        await Assert.That(native.UnhookCount).IsEqualTo(0x3);
        await Assert.That(listener.IsListening).IsFalse();
    }

    /// <summary>Verifies cleanup after a partial registration failure.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FailedRegistrationCleansUp()
    {
        var native = new FakeNative { FailSecond = true };
        using var listener = new WindowEvents(Host, 1, native);
        await Assert.That(listener.IsListening).IsFalse();
        await Assert.That(native.UnhookCount).IsEqualTo(0x2);
    }

    /// <summary>Verifies the event type filter across the Windows event range.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OnlyRelevantEventTypesPost()
    {
        var native = new FakeNative();
        using var listener = new WindowEvents(Host, 0x8100, native);
        for (uint eventType = 0; eventType <= 0x10000; eventType++)
        {
            listener.Acknowledge();
            native.Emit(eventType);
        }

        listener.Acknowledge();
        native.Emit(uint.MaxValue);
        await Assert.That(native.Posts).IsEqualTo(0x8);
    }

    /// <summary>Verifies that a null destination is rejected.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsNullWindow() => await Assert.That(static () => new WindowEvents(0, 1, new FakeNative())).Throws<ArgumentOutOfRangeException>();

    /// <summary>Verifies that Windows hooks can be registered and removed.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task NativeHooksCanBeInstalled()
    {
        bool listening;
        bool posted;
        using (var listener = new WindowEvents(1, 0x8100))
        {
            listening = listener.IsListening;
            posted = WindowEvents.NativeMethods.Instance.Post(0, 0x8100);
        }

        await Assert.That(listening).IsTrue();
        await Assert.That(posted).IsTrue();
    }

    /// <summary>A controllable native implementation.</summary>
    private sealed class FakeNative : IWindowEventNative
    {
        /// <summary>Gets the count of installed hook attempts.</summary>
        public int HookCount { get; private set; }

        /// <summary>Gets the count of removed hooks.</summary>
        public int UnhookCount { get; private set; }

        /// <summary>Gets or sets whether the second hook fails.</summary>
        public bool FailSecond { get; init; }

        /// <summary>Gets the post count.</summary>
        public int Posts { get; private set; }

        /// <summary>Gets or sets the post result.</summary>
        public bool PostResult { get; set; } = true;

        /// <summary>Gets whether the destination was correct.</summary>
        public bool DestinationMatches { get; private set; }

        /// <summary>Gets or sets the callback.</summary>
        private WinEventCallback? Callback { get; set; }

        /// <inheritdoc/>
        public nint Hook(uint minimum, uint maximum, WinEventCallback callback)
        {
            HookCount++;
            Callback = callback;
            return FailSecond && HookCount == 0x2 ? 0 : HookCount;
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Unhook(nint hook) => UnhookCount++;

        /// <inheritdoc/>
        public bool Post(nint window, uint message)
        {
            Posts++;
            DestinationMatches = window == Host && message == 0x8100;
            return PostResult;
        }

        /// <summary>Sends an event to the listener.</summary>
        /// <param name="eventType">The event type.</param>
        /// <param name="window">The window.</param>
        /// <param name="objectId">The object identifier.</param>
        /// <param name="childId">The child identifier.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Emit(uint eventType, nint window = 1, int objectId = 0, int childId = 0) =>
            Callback!(0, eventType, window, objectId, childId, 0, 0);
    }
}
