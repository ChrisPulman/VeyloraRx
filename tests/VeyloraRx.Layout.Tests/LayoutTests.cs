// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using VeyloraRx.Layout;

namespace VeyloraRx.Layout.Tests;

/// <summary>Exercises shell reservations without touching the desktop.</summary>
[System.Diagnostics.DebuggerDisplay("Layout tests")]
public sealed class LayoutTests
{
    /// <summary>Fixture CallbackMessage.</summary>
    private const int CallbackMessage = 1024;

    /// <summary>Fixture OtherMessage.</summary>
    private const int OtherMessage = 1023;

    /// <summary>Fixture WindowAndThickness.</summary>
    private const int WindowAndThickness = 10;

    /// <summary>Fixture SmallDisplay.</summary>
    private const int SmallDisplay = 100;

    /// <summary>Fixture OversizedThickness.</summary>
    private const int OversizedThickness = 101;

    /// <summary>Fixture PrimaryWidth.</summary>
    private const int PrimaryWidth = 1920;

    /// <summary>Fixture PrimaryHeight.</summary>
    private const int PrimaryHeight = 1080;

    /// <summary>Fixture TopThickness.</summary>
    private const int TopThickness = 20;

    /// <summary>Fixture LeftThickness.</summary>
    private const int LeftThickness = 30;

    /// <summary>Fixture RightThickness.</summary>
    private const int RightThickness = 40;

    /// <summary>Fixture BottomThickness.</summary>
    private const int BottomThickness = 50;

    /// <summary>Fixture DisplayHeight.</summary>
    private const int DisplayHeight = 800;

    /// <summary>Fixture DisplayRight.</summary>
    private const int DisplayRight = 900;

    /// <summary>Fixture ShortDisplay.</summary>
    private const int ShortDisplay = 600;

    /// <summary>Fixture BottomTop.</summary>
    private const int BottomTop = 750;

    /// <summary>Fixture RightLeft.</summary>
    private const int RightLeft = 860;

    /// <summary>Fixture LeftInset.</summary>
    private const int LeftInset = 70;

    /// <summary>Fixture QueryMessage.</summary>
    private const int QueryMessage = 2;

    /// <summary>Fixture CoordinateCount.</summary>
    private const int CoordinateCount = 4;

    /// <summary>Fixture ShellOffset.</summary>
    private const int ShellOffset = 5;

    /// <summary>Fixture Pointer64Size.</summary>
    private const int Pointer64Size = 8;

    /// <summary>Fixture Rectangle64Offset.</summary>
    private const int Rectangle64Offset = 24;

    /// <summary>Fixture Rectangle32Offset.</summary>
    private const int Rectangle32Offset = 16;

    /// <summary>Fixture AdjustedRight.</summary>
    private const int AdjustedRight = 25;

    /// <summary>Fixture AdjustedBottom.</summary>
    private const int AdjustedBottom = 35;

    /// <summary>Verifies all edges, callbacks, updates, and disposal.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ReservationLifecycle()
    {
        var platform = new FakePlatform();
        var reservation = new AppBarReservation(platform, WindowAndThickness, CallbackMessage, AppBarEdge.Top, TopThickness, new(-SmallDisplay, 0, DisplayRight, DisplayHeight));
        await Assert.That(reservation.Bounds).IsEqualTo(new(-SmallDisplay, 0, DisplayRight, TopThickness));
        await Assert.That(platform.Registered).IsTrue();
        await Assert.That(reservation.HandleMessage(OtherMessage, 1)).IsFalse();
        await Assert.That(reservation.HandleMessage(CallbackMessage, 0)).IsFalse();
        var nested = true;
        platform.DuringReserve = () => nested = reservation.HandleMessage(CallbackMessage, 1);
        await Assert.That(reservation.HandleMessage(CallbackMessage, 1)).IsTrue();
        await Assert.That(nested).IsFalse();
        reservation.Update(AppBarEdge.Left, LeftThickness, new(-SmallDisplay, 0, DisplayRight, DisplayHeight));
        await Assert.That(reservation.Bounds).IsEqualTo(new(-SmallDisplay, 0, -LeftInset, DisplayHeight));
        reservation.Update(AppBarEdge.Right, RightThickness, new(-SmallDisplay, 0, DisplayRight, DisplayHeight));
        await Assert.That(reservation.Bounds).IsEqualTo(new(RightLeft, 0, DisplayRight, DisplayHeight));
        reservation.Update(AppBarEdge.Bottom, BottomThickness, new(-SmallDisplay, 0, DisplayRight, DisplayHeight));
        await Assert.That(reservation.Bounds).IsEqualTo(new(-SmallDisplay, BottomTop, DisplayRight, DisplayHeight));
        reservation.Dispose();
        reservation.Dispose();
        await Assert.That(platform.Removed).IsEqualTo(1);
        await Assert.That(reservation.HandleMessage(CallbackMessage, 1)).IsFalse();
        await Assert.That(() => reservation.Update(AppBarEdge.Top, TopThickness, new(0, 0, DisplayHeight, ShortDisplay))).Throws<ObjectDisposedException>();
    }

    /// <summary>Rejects grants that leave the selected monitor or cannot hold the requested strip.</summary>
    /// <returns>Last valid geometry and release checks.</returns>
    [Test]
    public async Task RejectsInvalidGrants()
    {
        var platform = new FakePlatform();
        var display = new DisplayBounds(-SmallDisplay, 0, SmallDisplay, SmallDisplay);
        using var reservation = new AppBarReservation(platform, 1, CallbackMessage, AppBarEdge.Top, TopThickness, display);
        var prior = reservation.Bounds;
        foreach (var grant in new[]
        {
            prior with { Left = display.Left - 1 },
            prior with { Right = display.Right + 1 },
            prior with { Top = -1 },
            prior with { Bottom = display.Bottom + 1 },
        })
        {
            platform.Grant = grant;
            await Assert.That(() => reservation.HandleMessage(CallbackMessage, 1)).Throws<InvalidOperationException>();
            await Assert.That(reservation.Bounds).IsEqualTo(prior);
        }

        platform.Grant = prior with { Bottom = TopThickness - 1 };
        await Assert.That(() => reservation.HandleMessage(CallbackMessage, 1)).Throws<ArgumentOutOfRangeException>();
        platform.DuringReserve = reservation.Dispose;
        await Assert.That(reservation.HandleMessage(CallbackMessage, 1)).IsFalse();
        await Assert.That(platform.Removed).IsEqualTo(1);
        await Assert.That(platform.Moves).IsEqualTo(1);
    }

    /// <summary>Checks constructor failure cleanup and rejected geometry.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ValidationAndFailure()
    {
        var platform = new FakePlatform();
        await Assert.That(static () => new AppBarReservation(null!, 1, CallbackMessage, AppBarEdge.Top, WindowAndThickness, new(0, 0, SmallDisplay, SmallDisplay))).Throws<ArgumentNullException>();
        await Assert.That(() => new AppBarReservation(platform, 0, CallbackMessage, AppBarEdge.Top, WindowAndThickness, new(0, 0, SmallDisplay, SmallDisplay))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new AppBarReservation(platform, 1, 1, AppBarEdge.Top, WindowAndThickness, new(0, 0, SmallDisplay, SmallDisplay))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new AppBarReservation(platform, 1, CallbackMessage, (AppBarEdge)(-1), WindowAndThickness, new(0, 0, SmallDisplay, SmallDisplay))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new AppBarReservation(platform, 1, CallbackMessage, (AppBarEdge)CoordinateCount, WindowAndThickness, new(0, 0, SmallDisplay, SmallDisplay)))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new AppBarReservation(platform, 1, CallbackMessage, AppBarEdge.Top, 0, new(0, 0, SmallDisplay, SmallDisplay))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new AppBarReservation(platform, 1, CallbackMessage, AppBarEdge.Top, WindowAndThickness, new(0, 0, 0, SmallDisplay))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new AppBarReservation(platform, 1, CallbackMessage, AppBarEdge.Top, WindowAndThickness, new(0, 0, SmallDisplay, 0))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new AppBarReservation(platform, 1, CallbackMessage, AppBarEdge.Left, OversizedThickness, new(0, 0, SmallDisplay, SmallDisplay))).Throws<ArgumentOutOfRangeException>();
        platform.FailReserve = true;
        await Assert.That(() => new AppBarReservation(platform, 1, CallbackMessage, AppBarEdge.Top, WindowAndThickness, new(0, 0, SmallDisplay, SmallDisplay))).Throws<InvalidOperationException>();
        await Assert.That(platform.Removed).IsEqualTo(1);
    }

    /// <summary>Checks native ABI negotiation through an in-memory transport.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task NativeTransport()
    {
        var messages = new List<uint>();
        var parameters = new List<nint>();
        var platform = new NativeAppBarPlatform(
            (message, pointer) =>
        {
            messages.Add(message);
            var offsetToRect = IntPtr.Size == Pointer64Size ? Rectangle64Offset : Rectangle32Offset;
            parameters.Add(Marshal.ReadIntPtr(pointer, offsetToRect + (CoordinateCount * sizeof(int))));
            if (message == QueryMessage)
            {
                var rectangleOffset = IntPtr.Size == Pointer64Size ? Rectangle64Offset : Rectangle32Offset;
                for (var index = 0; index < CoordinateCount; index++)
                {
                    var offset = rectangleOffset + (index * sizeof(int));
                    Marshal.WriteInt32(pointer, offset, Marshal.ReadInt32(pointer, offset) + ShellOffset);
                }
            }

            return 1;
        },
            static (_, _, _, _, _) => true,
            static index => index == 0 ? PrimaryWidth : PrimaryHeight);
        await Assert.That(platform.PrimaryDisplay).IsEqualTo(new(0, 0, PrimaryWidth, PrimaryHeight));
        platform.Register(WindowAndThickness, CallbackMessage);
        foreach (var edge in new[] { AppBarEdge.Left, AppBarEdge.Top, AppBarEdge.Right, AppBarEdge.Bottom })
        {
            var bounds = platform.Reserve(WindowAndThickness, edge, new(0, 0, TopThickness, LeftThickness));
            await Assert.That(bounds).IsEqualTo(new(ShellOffset, ShellOffset, AdjustedRight, AdjustedBottom));
            platform.Move(WindowAndThickness, bounds);
        }

        platform.Remove(WindowAndThickness);
        await Assert.That(messages.Count).IsEqualTo(WindowAndThickness);
        await Assert.That(parameters.TrueForAll(static parameter => parameter == 0)).IsTrue();
        var failing = new NativeAppBarPlatform(static (_, _) => 0, static (_, _, _, _, _) => false, static _ => 0);
        await Assert.That(() => failing.Register(1, CallbackMessage)).Throws<InvalidOperationException>();
        await Assert.That(() => failing.Move(1, new(0, 0, WindowAndThickness, WindowAndThickness))).Throws<System.ComponentModel.Win32Exception>();
        _ = new NativeAppBarPlatform();
        var invalidWindow = new NativeAppBarPlatform(static (_, _) => 0, null, static _ => 0);
        await Assert.That(() => invalidWindow.Move(0, new(0, 0, WindowAndThickness, WindowAndThickness))).Throws<System.ComponentModel.Win32Exception>();
    }

    /// <summary>Captures host operations.</summary>
    [System.Diagnostics.DebuggerDisplay("Fake platform")]
    private sealed class FakePlatform : IAppBarPlatform
    {
        /// <summary>Gets whether registration occurred.</summary>
        public bool Registered { get; private set; }

        /// <summary>Gets removal count.</summary>
        public int Removed { get; private set; }

        /// <summary>Gets or sets simulated negotiation failure.</summary>
        public bool FailReserve { get; set; }

        /// <summary>Gets or sets a shell-adjusted rectangle.</summary>
        public DisplayBounds? Grant { get; set; }

        /// <summary>Gets the number of accepted moves.</summary>
        public int Moves { get; private set; }

        /// <summary>Gets or sets nested notification callback.</summary>
        public Action? DuringReserve { get; set; }

        /// <inheritdoc/>
        public void Register(nint window, uint callbackMessage) => Registered = true;

        /// <inheritdoc/>
        public DisplayBounds Reserve(nint window, AppBarEdge edge, DisplayBounds bounds)
        {
            if (FailReserve)
            {
                throw new InvalidOperationException("Simulated negotiation failure.");
            }

            DuringReserve?.Invoke();
            return Grant ?? bounds;
        }

        /// <inheritdoc/>
        public void Move(nint window, DisplayBounds bounds) => Moves++;

        /// <inheritdoc/>
        public void Remove(nint window) => Removed++;
    }
}
