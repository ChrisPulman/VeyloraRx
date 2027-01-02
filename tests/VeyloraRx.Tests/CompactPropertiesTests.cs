// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises system key routing without opening a real Windows property sheet.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks native selection, protected chords and both release sequences.</summary>
    /// <returns>Assertions after the private desktop closes.</returns>
    [Test]
    public async Task CompactPropertyShortcut()
    {
        var trace = await SessionTrace(CheckPropertyShortcut);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True|True|True");
    }

    /// <summary>Checks Alt+Up and a normal key release when Alt is released first.</summary>
    /// <returns>Assertions after the private desktop closes.</returns>
    [Test]
    public async Task CompactParentFolderShortcut()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Up = 38;
            const int Repeat = 1 << 30;
            using var fixture = new FilesFixture { AltDown = true };
            var host = fixture.Host;
            var marker = Path.Join(fixture.Child, "inside.txt");
            File.WriteAllText(marker, string.Empty);
            fixture.Open();
            host.Navigate(fixture.Child);
            fixture.Wait(1, marker);
            var input = PropertyKey(fixture) with { Word = Up };
            var handled = host.RouteKey(input, out _);
            fixture.Wait(InitialFileCount, fixture.Child);
            var repeated = host.RouteKey(input with { Data = Repeat }, out _);
            fixture.AltDown = false;
            var release = input with { Message = 0x101 };
            var paired = host.RouteKey(release, out _) && !host.RouteKey(release, out _);
            return [handled.ToString(), repeated.ToString(), paired.ToString(), (fixture.Count == InitialFileCount).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks popup reentrancy, selection bounds and emergency recovery.</summary>
    /// <returns>Assertions after the private desktop closes.</returns>
    [Test]
    public async Task CompactPropertyBoundaries()
    {
        var trace = await SessionTrace(CheckPropertyBoundaries);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True");
    }

    /// <summary>Checks the shared Windows property sheet worker on a mixed selection.</summary>
    /// <returns>Assertions after the private desktop closes.</returns>
    [Test]
    public async Task CompactBatchPropertyShortcut()
    {
        var trace = await SessionTrace(static () =>
        {
            using var fixture = new FilesFixture { AltDown = true };
            var calls = 0;
            fixture.ShowBatch = (_, _) =>
            {
                _ = Interlocked.Increment(ref calls);
                return 0;
            };
            fixture.Open();
            fixture.Host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
            _ = SendMessage(fixture.List, SetBrowserSelection, 1, -1);
            var handled = fixture.Host.RouteKey(PropertyKey(fixture), out _);
            FinishExplorer(fixture);
            return [handled.ToString(), calls.ToString(), fixture.PropertyRequests.Count.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|1|0");
    }

    /// <summary>Targets the active native file list.</summary>
    /// <param name="fixture">Private desktop.</param>
    /// <returns>System Enter press.</returns>
    private static NativeMessage PropertyKey(FilesFixture fixture) => new() { Window = fixture.List, Message = 0x104, Word = SubmitKey };

    /// <summary>Routes a live selection without first notifying the host of the changed row.</summary>
    /// <returns>Ownership and handoff observations.</returns>
    private static List<string> CheckPropertyShortcut()
    {
        const int Repeat = 1 << 30;
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        fixture.Open();
        host.Navigate(fixture.Data);
        var key = PropertyKey(fixture);
        var up = key with { Message = 0x105 };
        bool Bypassed(in NativeMessage input) => !host.RouteKey(input, out var pass) && pass;
        var trace = new List<string> { Bypassed(key).ToString() };
        fixture.Wait(InitialFileCount);
        trace.Add(Bypassed(key).ToString());
        fixture.AltDown = true;
        trace.Add(Bypassed(key with { Window = GetDlgItem(host.Panel, BrowserSearch) }).ToString());
        fixture.ControlDown = true;
        trace.Add(Bypassed(key).ToString());
        fixture.ControlDown = false;
        fixture.ShiftDown = true;
        trace.Add(Bypassed(key).ToString());
        fixture.ShiftDown = false;
        fixture.WindowsDown = true;
        trace.Add((Bypassed(key) && Bypassed(up)).ToString());
        fixture.WindowsDown = false;
        trace.Add((!host.RouteKey(key with { Word = 'D' }, out _) && Bypassed(key with { Data = Repeat })).ToString());
        _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, 1);
        trace.Add((host.RouteKey(key, out _) && host.RouteKey(key with { Data = Repeat }, out _)).ToString());
        trace.Add((fixture.PropertyRequests.Count == 1 && fixture.PropertyRequests[0].Path == fixture.File).ToString());
        trace.Add((host.RouteKey(up, out _) && Bypassed(up) && Bypassed(key)).ToString());
        return trace;
    }

    /// <summary>Exercises rejection while a popup or emergency request owns the desktop.</summary>
    /// <returns>Selection and release observations.</returns>
    private static List<string> CheckPropertyBoundaries()
    {
        const uint SetCount = 0x1A7;
        const int Excess = 1025;
        using var signal = new ManualResetEvent(false);
        using var fixture = new FilesFixture(reveal: signal) { AltDown = true };
        var host = fixture.Host;
        fixture.Open();
        var key = PropertyKey(fixture);
        bool Press() => host.RouteKey(key, out _) && host.RouteKey(key with { Message = 0x101 }, out _);
        _ = SendMessage(fixture.List, SetBrowserSelection, 0, -1);
        var trace = new List<string> { Press().ToString() };
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, 0);
        fixture.Popup = (_, _, _, _) =>
        {
            trace.Add(Press().ToString());
            return 0;
        };
        _ = SendMessage(host.Panel, Desktop.FileContextMessage, (nuint)fixture.List, -1);
        _ = SendMessage(fixture.List, SetCount, Excess, 0);
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, -1);
        trace.Add(Press().ToString());
        _ = SendMessage(fixture.List, SetCount, 1, 0);
        _ = SendMessage(fixture.List, SetBrowserSelection, 1, 0);
        _ = signal.Set();
        trace.Add(Press().ToString());
        trace.Add((fixture.PropertyRequests.Count == 0 && !fixture.Model.State.IsOpen).ToString());
        return trace;
    }
}
