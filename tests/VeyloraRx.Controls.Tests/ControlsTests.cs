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
    private const int ControlCount = 146;

    /// <summary>The successful shell result.</summary>
    private const int Success = 33;

    /// <summary>The shell error boundary.</summary>
    private const int Failure = 32;

    /// <summary>The expected URI launches.</summary>
    private const int UriCount = 119;

    /// <summary>The expected keyboard events.</summary>
    private const int KeyCount = 96;

    /// <summary>The key release flag.</summary>
    private const uint KeyUp = 2;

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

    /// <summary>Verifies documented settings pages resolve to their fixed destinations.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AdditionalSettingsRoutes()
    {
        string[] ids =
        [
            "savelocations", "storagepolicies", "storagerecommendations", "disksandvolumes", "deviceencryption",
            "autoplay", "camera", "pen", "devices-touch", "sync",
            "easeofaccess-audio", "easeofaccess-closedcaptioning", "easeofaccess-colorfilter", "easeofaccess-eyecontrol",
            "easeofaccess-hearingaids", "easeofaccess-highcontrast", "easeofaccess-keyboard", "easeofaccess-mouse",
            "easeofaccess-mousepointer", "easeofaccess-narrator", "easeofaccess-speechrecognition", "easeofaccess-cursor",
            "easeofaccess-visualeffects", "privacy-activityhistory", "privacy-feedback", "privacy-broadfilesystemaccess",
            "privacy-voiceactivation", "findmydevice", "windowsupdate-options", "windowsupdate-history",
        ];
        foreach (var id in ids)
        {
            var count = 0;
            foreach (var item in SystemControls.Items)
            {
                if (item.Id != id)
                {
                    continue;
                }

                count++;
                await Assert.That(item.Target).IsEqualTo($"ms-settings:{id}");
                await Assert.That(SystemControls.RequiresNativeDesktop(item)).IsFalse();
            }

            await Assert.That(count).IsEqualTo(1);
            var found = false;
            foreach (var item in SystemControls.Search(id))
            {
                found |= item.Id == id;
            }

            await Assert.That(found).IsTrue();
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
                && item.Id is not ("task-manager" or "volume-up" or "volume-down" or "mute" or "play" or "next" or "previous");
            await Assert.That(SystemControls.RequiresNativeDesktop(item)).IsEqualTo(native);
        }

        await Assert.That(targets.Count).IsEqualTo(UriCount);
        await Assert.That(events.Count).IsEqualTo(KeyCount);
        await Assert.That(events[0]).IsEqualTo(((byte)0x5B, 0U));
        await Assert.That(events[1]).IsEqualTo(((byte)0x5B, KeyUp));
        await Assert.That(() => launcher.Execute(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => launcher.Execute(new("bad", "Bad", "file:bad"))).Throws<ArgumentException>();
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
