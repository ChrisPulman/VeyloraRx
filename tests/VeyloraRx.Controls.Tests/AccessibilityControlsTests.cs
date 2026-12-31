// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls.Tests;

/// <summary>Verifies documented accessibility and input chords without sending desktop input.</summary>
public sealed class AccessibilityControlsTests
{
    /// <summary>The successful shell result.</summary>
    private const int Success = 33;

    /// <summary>The key release flag.</summary>
    private const uint KeyUp = 2;

    /// <summary>The unexpected shell failure message.</summary>
    private const string UnexpectedShell = "Unexpected shell handoff.";

    /// <summary>The newly registered shortcut identities.</summary>
    private static readonly string[] Shortcuts =
    [
        "magnifier-zoom-in", "magnifier-zoom-out", "magnifier-close", "narrator-toggle",
        "on-screen-keyboard", "live-captions", "color-filters-toggle", "high-contrast-toggle",
        "mouse-keys-toggle", "voice-typing-focus", "input-language-next", "input-language-previous",
        "input-option-previous",
    ];

    /// <summary>Checks virtual keys, scan codes, extended flags and reverse releases against fixed expectations.</summary>
    /// <param name="id">The registered command.</param>
    /// <param name="expected">The exact press and release trace as virtual key:scan code:flags.</param>
    /// <param name="nativeDesktop">Whether this chord uses the Windows key.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("magnifier-zoom-in", "5B:5B:1 6B:00:0 6B:00:2 5B:5B:3", true)]
    [Arguments("magnifier-zoom-out", "5B:5B:1 6D:00:0 6D:00:2 5B:5B:3", true)]
    [Arguments("magnifier-close", "5B:5B:1 1B:00:0 1B:00:2 5B:5B:3", true)]
    [Arguments("narrator-toggle", "5B:5B:1 11:00:0 0D:00:0 0D:00:2 11:00:2 5B:5B:3", true)]
    [Arguments("on-screen-keyboard", "5B:5B:1 11:00:0 4F:00:0 4F:00:2 11:00:2 5B:5B:3", true)]
    [Arguments("live-captions", "5B:5B:1 11:00:0 4C:00:0 4C:00:2 11:00:2 5B:5B:3", true)]
    [Arguments("color-filters-toggle", "5B:5B:1 11:00:0 43:00:0 43:00:2 11:00:2 5B:5B:3", true)]
    [Arguments("high-contrast-toggle", "A4:38:0 A0:2A:0 2C:37:1 2C:37:3 A0:2A:2 A4:38:2", false)]
    [Arguments("mouse-keys-toggle", "A4:38:0 A0:2A:0 90:45:1 90:45:3 A0:2A:2 A4:38:2", false)]
    [Arguments("voice-typing-focus", "5B:5B:1 12:00:0 48:00:0 48:00:2 12:00:2 5B:5B:3", true)]
    [Arguments("input-language-next", "5B:5B:1 20:00:0 20:00:2 5B:5B:3", true)]
    [Arguments("input-language-previous", "5B:5B:1 10:00:0 20:00:0 20:00:2 10:00:2 5B:5B:3", true)]
    [Arguments("input-option-previous", "5B:5B:1 11:00:0 20:00:0 20:00:2 11:00:2 5B:5B:3", true)]
    public async Task ExactShortcutEvents(string id, string expected, bool nativeDesktop)
    {
        var events = new List<string>();
        var extraInformation = new List<nuint>();
        var launcher = new WindowsControlLauncher(
            static (a, b, c, d, e, f) => throw new InvalidOperationException(UnexpectedShell),
            (key, scan, flags, extra) =>
            {
                events.Add($"{key:X2}:{scan:X2}:{flags}");
                extraInformation.Add(extra);
            },
            static _ => 0);
        var control = FindControl(id);
        await Assert.That(control.Target).IsEqualTo($"key:{id}");
        await Assert.That(SystemControls.RequiresNativeDesktop(control)).IsEqualTo(nativeDesktop);
        SystemControls.Execute(id, launcher);
        await Assert.That(string.Join(' ', events)).IsEqualTo(expected);
        foreach (var extra in extraInformation)
        {
            await Assert.That(extra).IsEqualTo((nuint)0);
        }

        await Assert.That(() => launcher.Execute(control with { Target = $"{control.Target} arbitrary" })).Throws<ArgumentException>();
        await Assert.That(() => launcher.Execute(control with { Title = "Unregistered shortcut" })).Throws<ArgumentException>();
        await Assert.That(() => SystemControls.Execute(control.Target, launcher)).Throws<ArgumentException>();
        await Assert.That(string.Join(' ', events)).IsEqualTo(expected);
    }

    /// <summary>Rejects held generic and side-specific modifiers before emitting any event.</summary>
    /// <param name="modifier">The physical modifier virtual key.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0x10)]
    [Arguments(0x11)]
    [Arguments(0x12)]
    [Arguments(0x5B)]
    [Arguments(0x5C)]
    [Arguments(0xA0)]
    [Arguments(0xA1)]
    [Arguments(0xA2)]
    [Arguments(0xA3)]
    [Arguments(0xA4)]
    [Arguments(0xA5)]
    public async Task HeldModifiersBlockAllShortcuts(int modifier)
    {
        var count = 0;
        var launcher = new WindowsControlLauncher(
            static (a, b, c, d, e, f) => throw new InvalidOperationException(UnexpectedShell),
            (key, scan, flags, extra) => count++,
            key => key == modifier ? short.MinValue : (short)0);
        foreach (var id in Shortcuts)
        {
            await Assert.That(() => SystemControls.Execute(id, launcher)).Throws<InvalidOperationException>();
        }

        await Assert.That(count).IsEqualTo(0);
    }

    /// <summary>Ignores the key-state recent-press bit and releases every attempted key after failures.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReleasesShortcutsAfterEveryEventFailure()
    {
        foreach (var id in Shortcuts)
        {
            var expected = new List<(byte Key, byte Scan, uint Flags)>();
            var healthy = new WindowsControlLauncher(
                static (a, b, c, d, e, f) => Success,
                (key, scan, flags, extra) => expected.Add((key, scan, flags)),
                static _ => 1);
            SystemControls.Execute(id, healthy);
            for (var failure = 0; failure < expected.Count; failure++)
            {
                var events = new List<(byte Key, byte Scan, uint Flags)>();
                var launcher = new WindowsControlLauncher(
                    static (a, b, c, d, e, f) => throw new InvalidOperationException(UnexpectedShell),
                    (key, scan, flags, extra) =>
                    {
                        events.Add((key, scan, flags));
                        if (events.Count - 1 == failure)
                        {
                            throw new InvalidOperationException("Injected keyboard failure.");
                        }
                    });
                await Assert.That(() => SystemControls.Execute(id, launcher)).Throws<InvalidOperationException>();
                await VerifyCleanup(events);
            }
        }
    }

    /// <summary>Keeps actions distinct from settings and never reserves the F23 native-access key.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task SettingsLabelsAndNativeAccess()
    {
        foreach (var item in SystemControls.Items)
        {
            if (!item.Id.StartsWith("easeofaccess", StringComparison.Ordinal))
            {
                continue;
            }

            await Assert.That(item.Title).EndsWith("settings");
            await Assert.That(item.Target).IsEqualTo($"ms-settings:{item.Id}");
        }

        var events = new List<byte>();
        var launcher = new WindowsControlLauncher(
            static (a, b, c, d, e, f) => Success,
            (key, scan, flags, extra) => events.Add(key));
        foreach (var id in Shortcuts)
        {
            SystemControls.Execute(id, launcher);
        }

        await Assert.That(events.Contains(0x86)).IsFalse();
        await Assert.That(FindControl("narrator-toggle").Title).IsEqualTo("Toggle Narrator");
        await Assert.That(FindControl("live-captions").Title).IsEqualTo("Open live captions");
        await Assert.That(SystemControls.Search("OSK")[0].Id).IsEqualTo("on-screen-keyboard");
    }

    /// <summary>Gets a catalogue item by its exact identity.</summary>
    /// <param name="id">The registered identity.</param>
    /// <returns>The catalogue item.</returns>
    /// <exception cref="InvalidOperationException">The shortcut is not registered.</exception>
    private static SystemControl FindControl(string id)
    {
        foreach (var item in SystemControls.Items)
        {
            if (item.Id == id)
            {
                return item;
            }
        }

        throw new InvalidOperationException("Missing shortcut.");
    }

    /// <summary>Checks reverse release order, including the key whose API call failed.</summary>
    /// <param name="events">The recorded input trace.</param>
    /// <returns>The assertion task.</returns>
    private static async Task VerifyCleanup(List<(byte Key, byte Scan, uint Flags)> events)
    {
        var pressed = new List<(byte Key, byte Scan, uint Flags)>();
        var released = new List<(byte Key, byte Scan, uint Flags)>();
        foreach (var item in events)
        {
            if ((item.Flags & KeyUp) == 0)
            {
                pressed.Add(item);
            }
            else
            {
                released.Add(item);
            }
        }

        await Assert.That(released.Count).IsEqualTo(pressed.Count);
        for (var index = 0; index < pressed.Count; index++)
        {
            var press = pressed[pressed.Count - index - 1];
            await Assert.That(released[index]).IsEqualTo((press.Key, press.Scan, press.Flags | KeyUp));
        }
    }
}
