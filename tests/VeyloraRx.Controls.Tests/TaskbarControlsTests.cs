// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls.Tests;

/// <summary>Checks Windows handoffs without issuing keyboard input to the active session.</summary>
public sealed class TaskbarControlsTests
{
    /// <summary>Verifies the native route, search order, displayed chord and reverse release sequence.</summary>
    /// <param name="id">Catalogue entry.</param>
    /// <param name="label">Keyboard shortcut.</param>
    /// <param name="keys">Expected virtual keys as hexadecimal bytes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("taskbar-focus", "Win + T", "5B54")]
    [Arguments("clock-flyout", "Win + Alt + D", "5B1244")]
    [Arguments("sound-output", "Win + Ctrl + V", "5B1156")]
    [Arguments("quick-assist", "Win + Ctrl + Q", "5B1151")]
    [Arguments("show-desktop", "Win + D", "5B44")]
    [Arguments("minimize-all", "Win + M", "5B4D")]
    [Arguments("restore-minimized", "Win + Shift + M", "5B104D")]
    [Arguments("file-explorer", "Win + E", "5B45")]
    [Arguments("jump-list-1", "Win + Alt + 1", "5B1231")]
    [Arguments("jump-list-2", "Win + Alt + 2", "5B1232")]
    [Arguments("jump-list-3", "Win + Alt + 3", "5B1233")]
    [Arguments("jump-list-4", "Win + Alt + 4", "5B1234")]
    [Arguments("jump-list-5", "Win + Alt + 5", "5B1235")]
    [Arguments("jump-list-6", "Win + Alt + 6", "5B1236")]
    [Arguments("jump-list-7", "Win + Alt + 7", "5B1237")]
    [Arguments("jump-list-8", "Win + Alt + 8", "5B1238")]
    [Arguments("jump-list-9", "Win + Alt + 9", "5B1239")]
    [Arguments("jump-list-10", "Win + Alt + 0", "5B1230")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RoutesWindowsKeys(string id, string label, string keys) => VerifyRoute(id, label, keys);

    /// <summary>Exercises every Windows position, including the zero key for position ten.</summary>
    /// <param name="action">Action prefix.</param>
    /// <param name="chord">Displayed modifiers.</param>
    /// <param name="prefix">Expected modifier bytes in press order.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("taskbar-open", "Win", "5B")]
    [Arguments("taskbar-new", "Win + Shift", "5B10")]
    [Arguments("taskbar-last", "Win + Ctrl", "5B11")]
    [Arguments("taskbar-admin", "Win + Ctrl + Shift", "5B1110")]
    public async Task PinnedApplicationRoutes(string action, string chord, string prefix)
    {
        const string Digits = "1234567890";
        for (var index = 0; index < Digits.Length; index++)
        {
            var id = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{action}-{index + 1}");
            await VerifyRoute(id, $"{chord} + {Digits[index]}", $"{prefix}3{Digits[index]}");
        }

        await Assert.That(SystemControls.Shortcut($"{action}-0")).IsNull();
        await Assert.That(SystemControls.Shortcut($"{action}-11")).IsNull();
    }

    /// <summary>Checks an approved binding without sending physical input.</summary>
    /// <param name="id">Action identifier.</param>
    /// <param name="label">Expected label.</param>
    /// <param name="keys">Expected virtual keys.</param>
    /// <returns>Asynchronous assertions.</returns>
    private static async Task VerifyRoute(string id, string label, string keys)
    {
        const int EventsPerKey = 2;
        const uint KeyUp = 2;
        var control = SystemControls.Search(label.Replace(" ", string.Empty, StringComparison.Ordinal))[0];
        await Assert.That(control.Id).IsEqualTo(id);
        await Assert.That(SystemControls.Shortcut(id)).IsEqualTo(label);
        await Assert.That(SystemControls.RequiresNativeDesktop(control)).IsTrue();
        var events = new List<(byte Key, bool Up)>();
        var launcher = new WindowsControlLauncher(
            static (_, _, _, _, _, _) => throw new InvalidOperationException(),
            (key, _, flags, _) => events.Add((key, (flags & KeyUp) != 0)));
        SystemControls.Execute(id, launcher);
        var expected = Convert.FromHexString(keys);
        await Assert.That(events.Count).IsEqualTo(expected.Length * EventsPerKey);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(events[i]).IsEqualTo((expected[i], false));
            await Assert.That(events[^(i + 1)]).IsEqualTo((expected[i], true));
        }
    }
}
