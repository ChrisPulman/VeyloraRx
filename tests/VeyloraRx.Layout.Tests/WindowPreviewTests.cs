// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;

namespace VeyloraRx.Layout.Tests;

/// <summary>Checks thumbnail ownership and geometry without desktop access.</summary>
[System.Diagnostics.DebuggerDisplay("Preview tests")]
public sealed class WindowPreviewTests
{
    /// <summary>Fixture value 2.</summary>
    private const int Value2 = 2;

    /// <summary>Fixture value 3.</summary>
    private const int Value3 = 3;

    /// <summary>Fixture value 4.</summary>
    private const int Value4 = 4;

    /// <summary>Fixture value 5.</summary>
    private const int Value5 = 5;

    /// <summary>Fixture value 6.</summary>
    private const int Value6 = 6;

    /// <summary>Fixture value 7.</summary>
    private const int Value7 = 7;

    /// <summary>Fixture value 8.</summary>
    private const int Value8 = 8;

    /// <summary>Fixture value 9.</summary>
    private const int Value9 = 9;

    /// <summary>Fixture value 25.</summary>
    private const int Value25 = 25;

    /// <summary>Fixture value 50.</summary>
    private const int Value50 = 50;

    /// <summary>Fixture value 75.</summary>
    private const int Value75 = 75;

    /// <summary>Fixture value 100.</summary>
    private const int Value100 = 100;

    /// <summary>Fixture value 150.</summary>
    private const int Value150 = 150;

    /// <summary>Fixture value 200.</summary>
    private const int Value200 = 200;

    /// <summary>Fixture value 250.</summary>
    private const int Value250 = 250;

    /// <summary>Fixture value 300.</summary>
    private const int Value300 = 300;

    /// <summary>Fixture value 400.</summary>
    private const int Value400 = 400;

    /// <summary>Checks fitting, reuse, replacement and cleanup.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task Lifecycle()
    {
        var native = new FakeNative();
        var preview = new WindowPreview(native);
        await Assert.That(preview.Show(1, Value2, new(0, 0, Value100, Value100))).IsTrue();
        await Assert.That(native.Properties.Destination).IsEqualTo(new(0, Value25, Value100, Value75));
        await Assert.That(native.Properties.Source).IsEqualTo(default(DisplayBounds));
        await Assert.That(native.Properties.ClientOnly).IsEqualTo(0);
        await Assert.That(native.Properties.Visible).IsEqualTo(1);
        await Assert.That(native.Properties.Opacity).IsEqualTo(byte.MaxValue);
        await Assert.That(native.Properties.Flags).IsEqualTo(ThumbnailProperties.DisplayFlags);
        await Assert.That(preview.Show(1, Value2, new(0, 0, Value400, Value400))).IsTrue();
        await Assert.That(native.Properties.Destination).IsEqualTo(new(Value100, Value150, Value300, Value250));
        await Assert.That(native.RegisterCount).IsEqualTo(1);
        await Assert.That(preview.Show(Value2, Value3, new(0, 0, Value100, Value100))).IsTrue();
        await Assert.That(native.RemoveCount).IsEqualTo(1);
        preview.Hide();
        preview.Hide();
        await Assert.That(native.RemoveCount).IsEqualTo(Value2);
        preview.Dispose();
        preview.Dispose();
        await Assert.That(() => preview.Show(1, Value2, new(0, 0, Value100, Value100))).Throws<ObjectDisposedException>();
    }

    /// <summary>Fits an overlay into its parent and updates the popup in its own coordinates.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task OverlayPlacementAndOwnership()
    {
        var native = new FakeNative();
        var preview = new WindowPreview(native);
        var area = new DisplayBounds(0, 0, Value400, Value400);
        var fitted = new DisplayBounds(Value100, Value150, Value300, Value250);
        var popup = new DisplayBounds(0, 0, Value200, Value100);

        await Assert.That(preview.ShowOverlay(1, Value2, area)).IsEqualTo(fitted);
        await Assert.That(native.Properties.Destination).IsEqualTo(popup);
        await Assert.That(preview.ShowOverlay(1, Value2, area)).IsEqualTo(fitted);
        await Assert.That(native.RegisterCount).IsEqualTo(1);
        await Assert.That(native.UpdateCount).IsEqualTo(1);

        await Assert.That(preview.Show(1, Value2, area)).IsTrue();
        await Assert.That(native.Properties.Destination).IsEqualTo(fitted);
        await Assert.That(preview.ShowOverlay(1, Value2, area)).IsEqualTo(fitted);
        await Assert.That(native.Properties.Destination).IsEqualTo(popup);
        await Assert.That(native.UpdateCount).IsEqualTo(Value3);

        var small = new DisplayBounds(0, 0, Value100, Value100);
        await Assert.That(preview.ShowOverlay(Value2, Value2, small)).IsEqualTo(new(0, Value25, Value100, Value75));
        await Assert.That(native.Properties.Destination).IsEqualTo(new(0, 0, Value100, Value50));
        await Assert.That(native.RegisterCount).IsEqualTo(Value2);
        await Assert.That(native.RemoveCount).IsEqualTo(1);
        preview.Hide();
        await Assert.That(native.RemoveCount).IsEqualTo(Value2);
        preview.Dispose();
        await Assert.That(() => preview.ShowOverlay(1, Value2, area)).Throws<ObjectDisposedException>();
    }

    /// <summary>Rejects each failed native operation and releases any allocated thumbnail.</summary>
    /// <param name="stage">Native failure to simulate.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(Value4)]
    [Arguments(Value5)]
    [Arguments(Value6)]
    [Arguments(Value7)]
    [Arguments(Value8)]
    [Arguments(Value9)]
    public async Task OverlayNativeFailures(int stage)
    {
        var native = new FakeNative { Stage = stage };
        using var preview = new WindowPreview(native);
        var area = new DisplayBounds(0, 0, Value100, Value100);
        await Assert.That(preview.ShowOverlay(1, Value2, area)).IsEqualTo(default(DisplayBounds));
        await Assert.That(native.RemoveCount).IsEqualTo(stage == Value5 ? 0 : 1);
    }

    /// <summary>Repeated selection skips redundant property updates but still validates the size and registration.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task UnchangedPlacement()
    {
        var native = new FakeNative();
        using var preview = new WindowPreview(native);
        var area = new DisplayBounds(0, 0, Value100, Value100);
        await Assert.That(preview.Show(1, Value2, area)).IsTrue();
        await Assert.That(preview.Show(1, Value2, area)).IsTrue();
        await Assert.That(native.UpdateCount).IsEqualTo(1);
        await Assert.That(preview.Show(1, Value3, area)).IsTrue();
        await Assert.That(native.UpdateCount).IsEqualTo(Value2);
        native.Stage = Value6;
        await Assert.That(preview.Show(1, Value3, area)).IsFalse();
        await Assert.That(native.RemoveCount).IsEqualTo(Value2);
        native.Stage = -1;
        await Assert.That(preview.Show(1, Value3, area)).IsTrue();
        await Assert.That(native.UpdateCount).IsEqualTo(Value3);
    }

    /// <summary>Checks every rejected input and native failure path.</summary>
    /// <param name="stage">Failure stage.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Value2)]
    [Arguments(Value3)]
    [Arguments(Value4)]
    [Arguments(Value5)]
    [Arguments(Value6)]
    [Arguments(Value7)]
    [Arguments(Value8)]
    [Arguments(Value9)]
    public async Task Failures(int stage)
    {
        var native = new FakeNative { Stage = stage };
        using var preview = new WindowPreview(native);
        var destination = stage == 0 ? 0 : 1;
        var source = stage == 1 ? 0 : Value2;
        var bounds = new DisplayBounds(0, 0, stage == Value2 ? 0 : Value100, stage == Value3 ? 0 : Value100);
        await Assert.That(preview.Show(destination, source, bounds)).IsFalse();
        preview.Hide();
        await Assert.That(native.RemoveCount).IsEqualTo(stage >= Value4 && stage != Value5 ? 1 : 0);
    }

    /// <summary>Rejects pseudo-handles before a call to the desktop compositor.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task InvalidHandlesNeverReachCompositor()
    {
        var native = new FakeNative();
        using var preview = new WindowPreview(native);
        var area = new DisplayBounds(0, 0, Value100, Value100);
        await Assert.That(preview.Show(-1, Value2, area)).IsFalse();
        await Assert.That(preview.Show(1, -1, area)).IsFalse();
        await Assert.That(native.RegisterCount).IsEqualTo(0);
    }

    /// <summary>Verifies the DWM native property order, including padding after the opacity byte.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task NativePropertyLayout()
    {
        const uint AllProperties = 0x1F;
        var value = new ThumbnailProperties
        {
            Flags = AllProperties,
            Destination = new(1, Value2, Value3, Value4),
            Source = new(Value5, Value6, Value7, Value8),
            Opacity = Value9,
            Visible = 1,
            ClientOnly = 1,
        };
        ThumbnailProperties[] values = [value];
        var fields = System.Runtime.InteropServices.MemoryMarshal.Cast<ThumbnailProperties, int>(values.AsSpan()).ToArray();
        int[] expected = [(int)AllProperties, 1, Value2, Value3, Value4, Value5, Value6, Value7, Value8, Value9, 1, 1];
        await Assert.That(fields.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Calls all system imports with invalid handles only.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task NativeFailures()
    {
        using var preview = new WindowPreview();
        await Assert.That(preview.Show(-1, -1, new(0, 0, Value100, Value100))).IsFalse();
        var native = new WindowPreviewNative();
        await Assert.That(native.Register(0, 0, out _)).IsLessThan(0);
        await Assert.That(native.QuerySize(0, out _)).IsLessThan(0);
        var properties = default(ThumbnailProperties);
        await Assert.That(native.Update(0, in properties)).IsLessThan(0);
        native.Unregister(0);
    }

    /// <summary>Captures DWM operations.</summary>
    [System.Diagnostics.DebuggerDisplay("Fake preview adapter")]
    private sealed class FakeNative : IWindowPreviewNative
    {
        /// <summary>Gets or sets failure stage.</summary>
        public int Stage { get; set; } = -1;

        /// <summary>Gets registration count.</summary>
        public int RegisterCount { get; private set; }

        /// <summary>Gets removal count.</summary>
        public int RemoveCount { get; private set; }

        /// <summary>Gets the number of property updates.</summary>
        public int UpdateCount { get; private set; }

        /// <summary>Gets last properties.</summary>
        public ThumbnailProperties Properties { get; private set; }

        /// <inheritdoc/>
        public int Register(nint destination, nint source, out nint thumbnail)
        {
            RegisterCount++;
            thumbnail = Stage == Value5 ? 0 : Value3;
            return Stage == Value4 ? -1 : 0;
        }

        /// <inheritdoc/>
        public int QuerySize(nint thumbnail, out ThumbnailSize size)
        {
            size = new() { Width = Stage == Value7 ? 0 : Value200, Height = Stage == Value8 ? 0 : Value100 };
            return Stage == Value6 ? -1 : 0;
        }

        /// <inheritdoc/>
        public int Update(nint thumbnail, in ThumbnailProperties properties)
        {
            UpdateCount++;
            Properties = properties;
            return Stage == Value9 ? -1 : 0;
        }

        /// <inheritdoc/>
        public void Unregister(nint thumbnail) => RemoveCount++;
    }
}
