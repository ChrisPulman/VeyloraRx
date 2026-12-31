// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using TUnit.Assertions;
using TUnit.Core;

namespace VeyloraRx.Clipboard.Tests;

/// <summary>Verifies ownership, malformed data, privacy, and bounded history.</summary>
[DebuggerDisplay("Clipboard tests")]
public sealed class ClipboardTests
{
    /// <summary>The test capacity.</summary>
    private const int Capacity = 2;

    /// <summary>The rejected text length.</summary>
    private const int MaximumLength = 524_288;

    /// <summary>Captures only readable and permitted producer text.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task CaptureUsesPrivacyAwareReader()
    {
        string? text = null;
        var history = new ClipboardHistory(Capacity, _ => text);
        history.SetSessionMonitoring(true);
        await Assert.That(history.Capture(0)).IsFalse();
        text = "permitted";
        await Assert.That(history.Capture(0)).IsTrue();
        await Assert.That(history.Capture(0)).IsFalse();
    }

    /// <summary>Checks write cleanup at every native failure boundary.</summary>
    /// <param name="failure">The failure to simulate.</param>
    /// <param name="success">The expected result.</param>
    /// <param name="closes">The expected close count.</param>
    /// <param name="frees">The expected free count.</param>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    [Arguments("allocate", false, 0, 0)]
    [Arguments("lock", false, 0, 1)]
    [Arguments("open", false, 0, 1)]
    [Arguments("empty", false, 1, 1)]
    [Arguments("set", false, 1, 1)]
    [Arguments("", true, 1, 0)]
    public async Task WritesReleaseOwnedResources(string failure, bool success, int closes, int frees)
    {
        using var native = new FakeClipboardNative { Failure = failure };
        var accessor = new ClipboardAccessor(native);
        await Assert.That(accessor.WriteText(1, "λ🙂")).IsEqualTo(success);
        await Assert.That(native.Closes).IsEqualTo(closes);
        await Assert.That(native.Frees).IsEqualTo(frees);
    }

    /// <summary>Verifies invalid text cannot begin native ownership.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task RejectsInvalidWrites()
    {
        using var native = new FakeClipboardNative();
        var accessor = new ClipboardAccessor(native);
        await Assert.That(accessor.WriteText(0, "text")).IsFalse();
        await Assert.That(accessor.WriteText(1, "a\0b")).IsFalse();
        await Assert.That(accessor.WriteText(1, new('x', MaximumLength))).IsFalse();
        await Assert.That(() => accessor.WriteText(1, null!)).Throws<ArgumentNullException>();
        await Assert.That(ClipboardText.WriteText(0, "safe")).IsFalse();
    }

    /// <summary>Checks bounded Unicode reading and cleanup.</summary>
    /// <param name="failure">The failure mode.</param>
    /// <param name="size">The advertised allocation size.</param>
    /// <param name="expected">Expected readable text.</param>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    [Arguments("open", 8, null)]
    [Arguments("lock", 8, null)]
    [Arguments("", 0, null)]
    [Arguments("", 1, null)]
    [Arguments("", 3, null)]
    [Arguments("", 1_048_578, null)]
    [Arguments("", 6, null)]
    [Arguments("", 8, "abc")]
    public async Task ReadsBoundedUnicode(string failure, int size, string? expected)
    {
        using var native = new FakeClipboardNative { Failure = failure };
        native.SetText("abc");
        native.Size = (nuint)size;
        await Assert.That(new ClipboardAccessor(native).ReadText(0)).IsEqualTo(expected);
        await Assert.That(native.Closes).IsEqualTo(failure == "open" ? 0 : 1);
    }

    /// <summary>Honors exclusion formats and fails closed on invalid privacy data.</summary>
    /// <param name="failure">The native failure.</param>
    /// <param name="excluded">Whether monitoring is excluded.</param>
    /// <param name="history">Whether the DWORD format is present.</param>
    /// <param name="flag">The DWORD value.</param>
    /// <param name="size">The advertised bytes.</param>
    /// <param name="allowed">Whether text is allowed.</param>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    [Arguments("", true, false, 1, 8, false)]
    [Arguments("register", false, false, 1, 8, false)]
    [Arguments("history registration", false, false, 1, 8, false)]
    [Arguments("viewer registration", false, false, 1, 8, false)]
    [Arguments("", false, true, 0, 8, false)]
    [Arguments("", false, true, 1, 2, false)]
    [Arguments("lock", false, true, 1, 4, false)]
    [Arguments("", false, true, 1, 8, false)]
    [Arguments("", false, true, 1, 4, true)]
    [Arguments("", false, true, 2, 4, false)]
    [Arguments("", false, false, 1, 8, true)]
    public async Task RespectsProducerPrivacy(string failure, bool excluded, bool history, int flag, int size, bool allowed)
    {
        using var native = new FakeClipboardNative { Failure = failure, Excluded = excluded, HistoryFlag = history };
        native.SetText("abc");
        Marshal.WriteInt32(native.Data, flag);
        native.Size = (nuint)size;
        var text = new ClipboardAccessor(native).Read(0, true);
        await Assert.That(text is not null).IsEqualTo(allowed);
    }

    /// <summary>Viewer opt-out and file selections exclude accompanying text even after rendering.</summary>
    /// <param name="files">Whether to advertise a shell selection instead of viewer exclusion.</param>
    /// <param name="delayed">Whether the extra format arrives during rendering.</param>
    /// <returns>Read and ownership assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task Read_MixedFormats_SkipsHistory(bool files, bool delayed)
    {
        var renders = 0;
        Action? onRender = null;
        using var native = new FakeClipboardNative { Render = () => onRender?.Invoke() };
        native.SetText("mixed");
        native.Files = !delayed && files;
        native.IgnoreViewer = !delayed && !files;
        onRender = () =>
        {
            renders++;
            native.Files = files;
            native.IgnoreViewer = !files;
        };
        var accessor = new ClipboardAccessor(native);
        await Assert.That(accessor.Read(0, true)).IsNull();
        await Assert.That(renders).IsEqualTo(delayed ? 1 : 0);
        await Assert.That(native.Unlocks).IsEqualTo(0);
        await Assert.That(accessor.ReadText(0)).IsEqualTo("mixed");
    }

    /// <summary>A producer may declare exclusion while rendering delayed Unicode content.</summary>
    /// <returns>Assertions on monitoring and direct reads.</returns>
    [Test]
    public async Task Read_ExclusionDuringRendering_RejectsHistoryOnly()
    {
        Action? render = null;
        using var native = new FakeClipboardNative { Render = () => render?.Invoke() };
        native.SetText("delayed");
        render = () => native.Excluded = true;
        var accessor = new ClipboardAccessor(native);
        await Assert.That(accessor.Read(0, true)).IsNull();
        await Assert.That(native.Unlocks).IsEqualTo(0);
        await Assert.That(accessor.ReadText(0)).IsEqualTo("delayed");
    }

    /// <summary>Reads a separate permission DWORD supplied alongside delayed text.</summary>
    /// <param name="permission">Producer consent value.</param>
    /// <param name="allowed">Expected privacy decision.</param>
    /// <returns>Assertions on retained text and native lock balance.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, true)]
    [Arguments(-1, false)]
    public async Task Capture_DelayedPermission_RequiresExplicitConsent(int permission, bool allowed)
    {
        const int PermissionAndText = 2;
        const string Content = "private synthetic sample";
        Action? render = null;
        using var native = new FakeClipboardNative { Render = () => render?.Invoke() };
        native.SetText(Content);
        render = () => native.RenderPermission(permission);
        ClipboardText.Context.Value = new(native);
        try
        {
            var history = new ClipboardHistory();
            history.SetSessionMonitoring(true);
            await Assert.That(history.Capture(0)).IsEqualTo(allowed);
            await Assert.That(history.Items.Count).IsEqualTo(allowed ? 1 : 0);
            await Assert.That(native.Unlocks).IsEqualTo(allowed ? PermissionAndText : 1);
            await Assert.That(native.Closes).IsEqualTo(1);
            if (allowed)
            {
                await Assert.That(history.Items[0].Text).IsEqualTo(Content);
            }
        }
        finally
        {
            ClipboardText.Context.Value = null;
        }
    }

    /// <summary>Checks allocation-free history misses and duplicate rejection with a cached reader.</summary>
    /// <returns>Allocation and retention assertions.</returns>
    [Test]
    public async Task History_RepeatedMisses_NoManagedAllocation()
    {
        const int Iterations = 1024;
        var history = new ClipboardHistory(Capacity, static _ => "synthetic");
        history.SetSessionMonitoring(true);
        await Assert.That(history.Capture(0)).IsTrue();
        await Assert.That(Misses(history)).IsTrue();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var valid = true;
        for (var index = 0; index < Iterations; index++)
        {
            valid &= Misses(history);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(valid).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);

        static bool Misses(ClipboardHistory history) =>
            !history.Capture(0) && !history.Pin(Guid.Empty, true) && !history.Remove(Guid.Empty) && history.Search("absent").Count == 0;
    }

    /// <summary>Checks eviction, pins, detached search, removal, and explicit clearing.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task HistoryRemainsBounded()
    {
        var history = new ClipboardHistory(Capacity);
        history.SetSessionMonitoring(true);
        await Assert.That(history.Add("first")).IsTrue();
        var first = history.Items[0].Id;
        await Assert.That(history.Pin(first, true)).IsTrue();
        await Assert.That(history.Add("second")).IsTrue();
        await Assert.That(history.Add("THIRD")).IsTrue();
        await Assert.That(history.Items.Count).IsEqualTo(Capacity);
        await Assert.That(history.Search("third").Count).IsEqualTo(1);
        await Assert.That(history.Pin(history.Items[0].Id, true)).IsTrue();
        await Assert.That(history.Add("fourth")).IsFalse();
        await Assert.That(history.Add("first")).IsFalse();
        await Assert.That(history.Add(string.Empty)).IsFalse();
        await Assert.That(history.Add(new('x', MaximumLength))).IsFalse();
        await Assert.That(history.Pin(Guid.Empty, true)).IsFalse();
        await Assert.That(history.Pin(first, false)).IsTrue();
        await Assert.That(history.Remove(first)).IsTrue();
        await Assert.That(history.Remove(first)).IsFalse();
        history.Clear();
        await Assert.That(history.Items.Count).IsEqualTo(0);
        await Assert.That(new ClipboardHistory().Items.Count).IsEqualTo(0);
        await Assert.That(static () => new ClipboardHistory(0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => history.Add(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => history.Search(null!)).Throws<ArgumentNullException>();
    }
}
