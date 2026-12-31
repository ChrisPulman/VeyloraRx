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
    public async Task RoutesWindowsKeys(string id, string label, string keys)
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
