// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;

namespace VeyloraRx.Controls.Tests;

/// <summary>Verifies catalogue search and safe native handoff contracts.</summary>
[System.Diagnostics.DebuggerDisplay("Controls tests")]
public sealed class ControlsTests
{
    /// <summary>The display identifier.</summary>
    private const string Display = "display";

    /// <summary>The expected catalogue size.</summary>
    private const int ControlCount = 339;

    /// <summary>The successful shell result.</summary>
    private const int Success = 33;

    /// <summary>The shell error boundary.</summary>
    private const int Failure = 32;

    /// <summary>The expected URI launches.</summary>
    private const int UriCount = 241;

    /// <summary>The expected keyboard events.</summary>
    private const int KeyCount = 506;

    /// <summary>The key release flag.</summary>
    private const uint KeyUp = 2;

    /// <summary>Keyboard controls that leave focus with the current desktop application.</summary>
    private static readonly string[] ForegroundControls =
    [
        "task-manager", "volume-up", "volume-down", "mute", "play", "next", "previous",
        "high-contrast-toggle", "mouse-keys-toggle",
    ];

    /// <summary>Verifies administration tools use absolute native paths and bounded arguments.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AdministrationDestinations()
    {
        (string Id, string File)[] destinations =
        [
            ("device-manager", "devmgmt.msc"), ("services", "services.msc"),
            ("event-viewer", "eventvwr.msc"), ("disk-management", "diskmgmt.msc"),
            ("computer-management", "compmgmt.msc"), ("user-certificates", "certmgr.msc"),
            ("computer-certificates", "certlm.msc"), ("task-scheduler", "taskschd.msc"),
            ("system-information", "msinfo32.exe"), ("resource-monitor", "resmon.exe"),
            ("directx-diagnostics", "dxdiag.exe"),
        ];
        var calls = new List<(string? Operation, string? Target, string? Arguments, nint Directory, int Show)>();
        var launcher = new WindowsControlLauncher(
            (window, operation, target, parameters, directory, show) =>
            {
                calls.Add((System.Runtime.InteropServices.Marshal.PtrToStringUni(operation),
                    System.Runtime.InteropServices.Marshal.PtrToStringUni(target),
                    System.Runtime.InteropServices.Marshal.PtrToStringUni(parameters), directory, show));
                return Success;
            },
            static (key, scan, flags, extra) => throw new InvalidOperationException("Unexpected keyboard handoff."));
        foreach (var (id, file) in destinations)
        {
            SystemControl control = null!;
            foreach (var item in SystemControls.Search(id))
            {
                if (item.Id == id)
                {
                    control = item;
                }
            }

            await Assert.That(control.Target).IsEqualTo($"native:{file}");
            await Assert.That(SystemControls.RequiresNativeDesktop(control)).IsFalse();
            SystemControls.Execute(id, launcher);
            var console = file.EndsWith(".msc", StringComparison.Ordinal);
            var executable = Path.Combine(Environment.SystemDirectory, console ? "mmc.exe" : file);
            var arguments = console ? $"\"{Path.Combine(Environment.SystemDirectory, file)}\"" : null;
            await Assert.That(calls[^1]).IsEqualTo(("open", executable, arguments, (nint)0, 1));
            await Assert.That(() => launcher.Execute(control with { Target = $"{control.Target} /computer:remote" })).Throws<ArgumentException>();
            await Assert.That(() => launcher.Execute(control with { Title = "Unregistered tool" })).Throws<ArgumentException>();
            await Assert.That(() => SystemControls.Execute(control.Target, launcher)).Throws<ArgumentException>();
        }

        await Assert.That(calls.Count).IsEqualTo(destinations.Length);
        var denied = new WindowsControlLauncher(
            static (window, operation, target, parameters, directory, show) => Failure,
            static (key, scan, flags, extra) => { });
        await Assert.That(() => SystemControls.Execute("services", denied)).Throws<Win32Exception>();
    }

    /// <summary>Verifies all commands use fixed destinations and searchable fields.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CatalogueAndSearch()
    {
        await Assert.That(SystemControls.Items.Count).IsEqualTo(ControlCount);
        await Assert.That(SystemControls.Search(null).Count).IsEqualTo(ControlCount);
        await Assert.That(SystemControls.Search(" ").Count).IsEqualTo(ControlCount);
        await Assert.That(SystemControls.Search("missing").Count).IsEqualTo(0);
        await Assert.That(SystemControls.Search(" DISPLAY ")[0].Id).IsEqualTo(Display);
        await Assert.That(SystemControls.Search("network-wifi")[0].Title).IsEqualTo("Wi-Fi");
        await Assert.That(SystemControls.Search("ms-screenclip:")[0].Id).IsEqualTo("screenshot");
        await Assert.That(SystemControls.Search("snipping")[0].Title).IsEqualTo("Capture with Snipping Tool");
        var destinations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in SystemControls.Items)
        {
            await Assert.That(destinations.Add(item.Id)).IsTrue();
            await Assert.That(item.Target.Length > 0).IsTrue();
        }
    }

    /// <summary>Checks compact input, visible labels and aliases without accepting arbitrary key sequences.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ShortcutSearchUsesOnlyRegisteredBindings()
    {
        const int PowerAliases = 4;
        var compact = SystemControls.Search("  win+ctrl+enter  ");
        var spaced = SystemControls.Search("Win + Ctrl + Enter");
        var contrast = SystemControls.Search("Left Alt+Left Shift+Print Screen");
        await Assert.That(compact.Count).IsEqualTo(1);
        await Assert.That(compact[0].Id).IsEqualTo("narrator-toggle");
        await Assert.That(spaced.Count).IsEqualTo(1);
        await Assert.That(spaced[0]).IsEqualTo(compact[0]);
        await Assert.That(contrast.Count).IsEqualTo(1);
        await Assert.That(contrast[0].Id).IsEqualTo("high-contrast-toggle");
        await Assert.That(SystemControls.Search("Win+X").Count).IsEqualTo(PowerAliases);
        await Assert.That(SystemControls.Search("Win+Ctrl+Alt+Unknown")).IsEmpty();
        await Assert.That(SystemControls.Shortcut("mute")).IsNull();
        await Assert.That(SystemControls.Shortcut("not-registered")).IsNull();
        await Assert.That(static () => SystemControls.Matches(null!, "test")).Throws<ArgumentNullException>();
        await Assert.That(static () => SystemControls.Matches(SystemControls.Items[0], null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SystemControls.Execute("Win+X")).Throws<ArgumentException>();
    }

    /// <summary>Checks complete key names, mixed chord separators and malformed input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ShortcutKeysAndMixedSpacing()
    {
        var narrator = SystemControls.Search("Win +Ctrl+\t Enter")[0];
        await Assert.That(narrator.Id).IsEqualTo("narrator-toggle");
        await Assert.That(SystemControls.Matches(narrator, "Enter")).IsTrue();
        await Assert.That(SystemControls.Matches(narrator, "nte")).IsFalse();
        await Assert.That(SystemControls.Matches(narrator, "Ctrl  +  EN")).IsTrue();
        await Assert.That(SystemControls.Matches(narrator, "Win +  Ctrl+Enter+")).IsFalse();
        await Assert.That(SystemControls.Matches(narrator, "Win +  Ctrl++Enter")).IsFalse();
        await Assert.That(SystemControls.Search("Left Alt\t+Left Shift +  Print Screen")[0].Id).IsEqualTo("high-contrast-toggle");
        const int LongPaste = 1024;
        await Assert.That(SystemControls.Search($"Win + Ctrl + Enter{new string('x', LongPaste)}")).IsEmpty();
    }

    /// <summary>Verifies documented settings pages resolve to their fixed destinations.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AdditionalSettingsRoutes()
    {
        string[] ids =
        [
            "regionlanguage-jpnime", "regionlanguage-korime", "regionlanguage-bpmfime",
            "regionlanguage-cangjieime", "regionlanguage-quickime", "regionlanguage-chsime-pinyin",
            "regionlanguage-chsime-pinyin-domainlexicon", "regionlanguage-chsime-pinyin-keyconfig", "regionlanguage-chsime-pinyin-udp",
            "regionlanguage-chsime-wubi", "regionlanguage-chsime-wubi-udp", "connecteddevices",
            "deviceusage", "wheel", "personalization-textinput-copilot-hardwarekey",
            "privacy-general", "presence", "signinoptions-dynamiclock",
            "workplace-provisioning", "windowsdefender", "windowsinsider",
            "gaming-fullscreen",
            "savelocations", "storagepolicies", "storagerecommendations", "disksandvolumes", "deviceencryption",
            "autoplay", "camera", "pen", "devices-touch", "sync",
            "easeofaccess-audio", "easeofaccess-closedcaptioning", "easeofaccess-colorfilter", "easeofaccess-eyecontrol",
            "easeofaccess-hearingaids", "easeofaccess-highcontrast", "easeofaccess-keyboard", "easeofaccess-mouse",
            "easeofaccess-mousepointer", "easeofaccess-narrator", "easeofaccess-speechrecognition", "easeofaccess-cursor",
            "easeofaccess-visualeffects", "privacy-activityhistory", "privacy-feedback", "privacy-broadfilesystemaccess",
            "privacy-voiceactivation", "findmydevice", "windowsupdate-options", "windowsupdate-history",
            "display-advanced", "display-advancedgraphics", "display-advancedgraphics-default",
            "sound-devices", "sound-defaultinputproperties", "sound-defaultoutputproperties", "quiethours",
            "quietmomentsscheduled", "quietmomentspresentation", "quietmomentsgame", "energyrecommendations",
            "batterysaver", "batterysaver-usagedetails", "crossdevice", "mobile-devices", "pen-button",
            "keyboard-advanced", "devicestyping-hwkbtextsuggestions", "network-wifisettings",
            "network-advancedsettings", "network-cellular", "network-dialup", "personalization-start",
            "personalization-start-places", "personalization-lighting", "personalization-textinput",
            "personalization-touchkeyboard", "themes", "appsforwebsites", "videoplayback", "workplace",
            "otherusers", "assignedaccess", "family-group", "regionformatting", "speech", "gaming-gamebar",
            "gaming-gamedvr", "privacy-accountinfo", "privacy-appdiagnostics",
            "privacy-automaticfiledownloads", "privacy-calendar", "privacy-callhistory", "privacy-contacts",
            "privacy-documents", "privacy-downloadsfolder", "privacy-email", "privacy-eyetracker",
            "privacy-graphicscaptureprogrammatic", "privacy-graphicscapturewithoutborder",
            "privacy-speechtyping", "privacy-messaging", "privacy-motion", "privacy-musiclibrary",
            "privacy-notifications", "privacy-customdevices", "privacy-phonecalls", "privacy-pictures",
            "privacy-radios", "privacy-speech", "privacy-tasks", "privacy-videos", "search-permissions",
            "search-moredetails", "activation", "developers", "windowsupdate-activehours",
            "windowsupdate-optionalupdates", "windowsupdate-restartoptions", "delivery-optimization",
            "delivery-optimization-activity", "delivery-optimization-advanced",
        ];
        foreach (var id in ids)
        {
            var route = SystemControls.FindById(id);
            await Assert.That(route).IsNotNull();
            await Assert.That(route!.Target).IsEqualTo($"ms-settings:{id}");
            await Assert.That(SystemControls.RequiresNativeDesktop(route)).IsFalse();
            var matches = 0;
            foreach (var item in SystemControls.Search(id))
            {
                if (item.Id == id)
                {
                    matches++;
                }
            }

            await Assert.That(matches).IsEqualTo(1);
        }
    }

    /// <summary>Verifies fixed Explorer destinations and their shell handoff.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExplorerDestinations()
    {
        (string Id, string Target)[] destinations =
        [
            ("this-pc", "shell:MyComputerFolder"),
            ("downloads", "shell:Downloads"),
            ("documents", "shell:Personal"),
            ("pictures", "shell:My Pictures"),
            ("videos", "shell:My Video"),
            ("music", "shell:My Music"),
            ("desktop", "shell:Desktop"),
            ("recycle-bin", "shell:RecycleBinFolder"),
            ("network-folder", "shell:NetworkPlacesFolder"),
            ("control-panel", "shell:ControlPanelFolder"),
            ("apps-folder", "shell:AppsFolder"),
            ("windows-tools", "shell:Common Administrative Tools"),
            ("network-connections", "shell:ConnectionsFolder"),
            ("printers-folder", "shell:PrintersFolder"),
            ("fonts-folder", "shell:Fonts"),
            ("libraries", "shell:Libraries"),
            ("profile", "shell:Profile"),
            ("recent-items", "shell:Recent"),
            ("send-to", "shell:SendTo"),
            ("startup-folder", "shell:Startup"),
        ];
        var calls = new List<(string? Operation, string? Target, nint Parameters, nint Directory, int Show)>();
        var launcher = new WindowsControlLauncher(
            (window, operation, target, parameters, directory, show) =>
            {
                calls.Add((System.Runtime.InteropServices.Marshal.PtrToStringUni(operation), System.Runtime.InteropServices.Marshal.PtrToStringUni(target), parameters, directory, show));
                return Success;
            },
            static (key, scan, flags, extra) => throw new InvalidOperationException("Unexpected keyboard handoff."));
        foreach (var (id, target) in destinations)
        {
            var found = 0;
            foreach (var item in SystemControls.Search(id))
            {
                if (item.Id != id)
                {
                    continue;
                }

                found++;
                await Assert.That(item.Target).IsEqualTo(target);
                await Assert.That(SystemControls.RequiresNativeDesktop(item)).IsFalse();
            }

            await Assert.That(found).IsEqualTo(1);
            SystemControls.Execute(id, launcher);
            await Assert.That(calls[^1]).IsEqualTo(("open", target, (nint)0, (nint)0, 1));
        }

        await Assert.That(calls.Count).IsEqualTo(destinations.Length);
        await Assert.That(() => launcher.Execute(new("downloads", "Downloads", "shell:Downloads & arbitrary"))).Throws<ArgumentException>();
        await Assert.That(() => SystemControls.Execute("shell:Downloads", launcher)).Throws<ArgumentException>();
    }

    /// <summary>Verifies execution rejects arbitrary targets and propagates shell errors.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NativeHandoffs()
    {
        var targets = new List<string>();
        var events = new List<(byte Key, uint Flags)>();
        var launcher = new WindowsControlLauncher(
            (window, operation, target, parameters, directory, show) =>
            {
                targets.Add(System.Runtime.InteropServices.Marshal.PtrToStringUni(target)!);
                return Success;
            },
            (key, scan, flags, extra) => events.Add((key, flags)));
        foreach (var item in SystemControls.Items)
        {
            SystemControls.Execute(item.Id, launcher);
            var native = item.Target.StartsWith("key:", StringComparison.Ordinal)
                && Array.IndexOf(ForegroundControls, item.Id) < 0;
            await Assert.That(SystemControls.RequiresNativeDesktop(item)).IsEqualTo(native);
        }

        await Assert.That(targets.Count).IsEqualTo(UriCount);
        await Assert.That(events.Count).IsEqualTo(KeyCount);
        await Assert.That(events[0]).IsEqualTo(((byte)0x5B, 1U));
        await Assert.That(events[1]).IsEqualTo(((byte)0x5B, 1U | KeyUp));
        await Assert.That(() => launcher.Execute(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => launcher.Execute(new("bad", "Bad", "file:bad"))).Throws<ArgumentException>();
        var unknownChord = SystemControls.Items[0] with { Target = "key:unknown" };
        await Assert.That(SystemControls.RequiresNativeDesktop(unknownChord)).IsFalse();
        await Assert.That(() => launcher.Execute(unknownChord)).Throws<ArgumentException>();
        await Assert.That(events.Count).IsEqualTo(KeyCount);
        await Assert.That(targets.Count).IsEqualTo(UriCount);
        var modified = SystemControls.Items[0] with { Id = "changed", Title = "Changed", Target = "file:bad" };
        await Assert.That(() => launcher.Execute(modified)).Throws<ArgumentException>();
        await Assert.That(() => SystemControls.Execute("bad", launcher)).Throws<ArgumentException>();
        await Assert.That(() => SystemControls.Execute(" ", launcher)).Throws<ArgumentException>();
        await Assert.That(static () => SystemControls.Execute(Display, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SystemControls.Execute("bad")).Throws<ArgumentException>();
        await Assert.That(static () => new WindowsControlLauncher(null!, static (key, scan, flags, extra) => { })).Throws<ArgumentNullException>();
        await Assert.That(static () => new WindowsControlLauncher(static (window, operation, target, parameters, directory, show) => Success, null!)).Throws<ArgumentNullException>();
        var failed = new WindowsControlLauncher(static (window, operation, target, parameters, directory, show) => Failure, static (key, scan, flags, extra) => { });
        await Assert.That(() => SystemControls.Execute(Display, failed)).Throws<Win32Exception>();
    }

    /// <summary>Verifies keyboard handoffs never retain modifiers after failures.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task KeyboardFailureCleanup()
    {
        await Assert.That(static () => SystemControls.RequiresNativeDesktop(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new WindowsControlLauncher(static (a, b, c, d, e, f) => Success, static (a, b, c, d) => { }, null!)).Throws<ArgumentNullException>();
        var events = new List<(byte Key, uint Flags)>();
        var blocked = new WindowsControlLauncher(static (a, b, c, d, e, f) => Success, (key, scan, flags, extra) => events.Add((key, flags)), static _ => -1);
        await Assert.That(() => SystemControls.Execute("run", blocked)).Throws<InvalidOperationException>();
        await Assert.That(events.Count).IsEqualTo(0);
        const int SequenceEventCount = 6;
        for (var failureIndex = 0; failureIndex < SequenceEventCount; failureIndex++)
        {
            events.Clear();
            var count = 0;
            var launcher = new WindowsControlLauncher(static (a, b, c, d, e, f) => Success, (key, scan, flags, extra) =>
            {
                events.Add((key, flags));
                var current = count;
                count++;
                if (current == failureIndex)
                {
                    throw new InvalidOperationException("Injected keyboard failure.");
                }
            });
            await Assert.That(() => SystemControls.Execute("task-manager", launcher)).Throws<InvalidOperationException>();
            await Assert.That(events[^1]).IsEqualTo(((byte)0x11, KeyUp));
            foreach (var item in events)
            {
                if (item.Flags == 0)
                {
                    await Assert.That(events.Contains((item.Key, KeyUp))).IsTrue();
                }
            }
        }
    }
}
