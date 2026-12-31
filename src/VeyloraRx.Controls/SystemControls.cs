// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls;

/// <summary>Trusted Windows destinations and typed command search.</summary>
public static class SystemControls
{
    /// <summary>The power settings destination.</summary>
    private const string PowerSettings = "ms-settings:powersleep";

    /// <summary>The power user menu gesture.</summary>
    private const string PowerMenu = "key:win-x";

    /// <summary>Gets all available controls.</summary>
    public static IReadOnlyList<SystemControl> Items { get; } = Array.AsReadOnly<SystemControl>(
    [
        new("start", "Windows Start", "key:start"),
        new("run", "Run", "key:run"),
        new("search", "Windows Search", "key:search"),
        new("quick-settings", "Windows Quick Settings", "key:quick-settings"),
        new("notification-center", "Windows notifications and calendar", "key:notifications"),
        new("tray-focus", "Windows notification area", "key:tray"),
        new("task-view", "Windows Task View", "key:task-view"),
        new("task-manager", "Task Manager", "key:task-manager"),
        new("native-clipboard", "Windows clipboard history", "key:clipboard"),
        new("cast", "Cast", "key:cast"),
        new("projection", "Projection", "key:projection"),
        new("emoji", "Emoji picker", "key:emoji"),
        new("dictation", "Voice typing", "key:dictation"),
        new("widgets", "Widgets", "key:widgets"),
        new("gamebar", "Xbox Game Bar", "key:gamebar"),
        new("snap-layouts", "Windows Snap layouts", "key:snap"),
        new("accessibility", "Windows Accessibility", "key:accessibility"),
        new("settings", "Settings home", "ms-settings:"),

        // Windows Shell known-folder names: https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid
        new("this-pc", "This PC", "shell:MyComputerFolder"),
        new("downloads", "Downloads", "shell:Downloads"),
        new("documents", "Documents", "shell:Personal"),
        new("pictures", "Pictures", "shell:My Pictures"),
        new("videos", "Videos", "shell:My Video"),
        new("music", "Music", "shell:My Music"),
        new("desktop", "Desktop", "shell:Desktop"),
        new("recycle-bin", "Recycle Bin", "shell:RecycleBinFolder"),
        new("network-folder", "Network", "shell:NetworkPlacesFolder"),
        new("control-panel", "Control Panel", "shell:ControlPanelFolder"),
        new("apps-folder", "All applications", "shell:AppsFolder"),
        new("windows-tools", "Windows Tools", "shell:Common Administrative Tools"),

        // Fixed local administration consoles; never accept executable paths or arguments from search text.
        new("device-manager", "Device Manager", "native:devmgmt.msc"),
        new("services", "Services", "native:services.msc"),
        new("event-viewer", "Event Viewer", "native:eventvwr.msc"),
        new("disk-management", "Disk Management", "native:diskmgmt.msc"),
        new("computer-management", "Computer Management", "native:compmgmt.msc"),
        new("user-certificates", "Certificates - current user", "native:certmgr.msc"),
        new("computer-certificates", "Certificates - local computer", "native:certlm.msc"),
        new("task-scheduler", "Task Scheduler", "native:taskschd.msc"),
        new("system-information", "System Information", "native:msinfo32.exe"),
        new("resource-monitor", "Resource Monitor", "native:resmon.exe"),
        new("directx-diagnostics", "DirectX Diagnostic Tool", "native:dxdiag.exe"),
        new("network-connections", "Network connections", "shell:ConnectionsFolder"),
        new("printers-folder", "Printers", "shell:PrintersFolder"),
        new("fonts-folder", "Fonts", "shell:Fonts"),
        new("libraries", "Libraries", "shell:Libraries"),
        new("profile", "User profile", "shell:Profile"),
        new("recent-items", "Recent items", "shell:Recent"),
        new("send-to", "Send to destinations", "shell:SendTo"),
        new("startup-folder", "Startup folder", "shell:Startup"),
        new("system", "System settings", "ms-settings:system"),
        new("devices", "Devices settings", "ms-settings:devices"),
        new("network", "Network and internet", "ms-settings:network"),
        new("personalization", "Personalization", "ms-settings:personalization"),
        new("accounts", "Accounts", "ms-settings:accounts"),
        new("privacy", "Privacy and security", "ms-settings:privacy"),
        new("recovery", "Recovery", "ms-settings:recovery"),
        new("security", "Open Windows Security", "windowsdefender:"),
        new("display", "Display", "ms-settings:display"),
        new("nightlight", "Night light", "ms-settings:nightlight"),
        new("sound", "Sound", "ms-settings:sound"),
        new("apps-volume", "Volume mixer", "ms-settings:apps-volume"),
        new("notifications", "Notifications", "ms-settings:notifications"),
        new("powersleep", "Power and sleep", PowerSettings),
        new("storagesense", "Storage", "ms-settings:storagesense"),
        new("savelocations", "Default save locations", "ms-settings:savelocations"),
        new("storagepolicies", "Storage Sense", "ms-settings:storagepolicies"),
        new("storagerecommendations", "Storage recommendations", "ms-settings:storagerecommendations"),
        new("disksandvolumes", "Disks and volumes", "ms-settings:disksandvolumes"),
        new("deviceencryption", "Device encryption", "ms-settings:deviceencryption"),
        new("multitasking", "Multitasking", "ms-settings:multitasking"),
        new("project", "Projecting to this PC", "ms-settings:project"),
        new("clipboard", "Clipboard", "ms-settings:clipboard"),
        new("remotedesktop", "Remote Desktop", "ms-settings:remotedesktop"),
        new("about", "About this PC", "ms-settings:about"),
        new("bluetooth", "Bluetooth", "ms-settings:bluetooth"),
        new("autoplay", "AutoPlay", "ms-settings:autoplay"),
        new("camera", "Cameras", "ms-settings:camera"),
        new("pen", "Pen and Windows Ink", "ms-settings:pen"),
        new("devices-touch", "Touch", "ms-settings:devices-touch"),
        new("printers", "Printers and scanners", "ms-settings:printers"),
        new("mousetouchpad", "Mouse", "ms-settings:mousetouchpad"),
        new("devices-touchpad", "Touchpad", "ms-settings:devices-touchpad"),
        new("typing", "Typing", "ms-settings:typing"),
        new("usb", "USB", "ms-settings:usb"),
        new("network-wifi", "Wi-Fi", "ms-settings:network-wifi"),
        new("network-ethernet", "Ethernet", "ms-settings:network-ethernet"),
        new("network-vpn", "VPN", "ms-settings:network-vpn"),
        new("network-mobilehotspot", "Mobile hotspot", "ms-settings:network-mobilehotspot"),
        new("network-airplanemode", "Airplane mode", "ms-settings:network-airplanemode"),
        new("network-proxy", "Proxy", "ms-settings:network-proxy"),
        new("personalization-background", "Background", "ms-settings:personalization-background"),
        new("colors", "Colours", "ms-settings:colors"),
        new("lockscreen", "Lock screen", "ms-settings:lockscreen"),
        new("fonts", "Fonts", "ms-settings:fonts"),
        new("taskbar", "Taskbar", "ms-settings:taskbar"),
        new("appsfeatures", "Installed apps", "ms-settings:appsfeatures"),
        new("defaultapps", "Default apps", "ms-settings:defaultapps"),
        new("startupapps", "Startup apps", "ms-settings:startupapps"),
        new("optionalfeatures", "Optional features", "ms-settings:optionalfeatures"),
        new("yourinfo", "Your info", "ms-settings:yourinfo"),
        new("signinoptions", "Sign-in options", "ms-settings:signinoptions"),
        new("emailandaccounts", "Email and accounts", "ms-settings:emailandaccounts"),
        new("sync", "Windows backup and sync", "ms-settings:sync"),
        new("dateandtime", "Date and time", "ms-settings:dateandtime"),
        new("regionlanguage", "Language and region", "ms-settings:regionlanguage"),
        new("gaming-gamemode", "Game Mode", "ms-settings:gaming-gamemode"),
        new("easeofaccess", "Accessibility", "ms-settings:easeofaccess"),
        new("easeofaccess-magnifier", "Magnifier", "ms-settings:easeofaccess-magnifier"),
        new("easeofaccess-audio", "Accessibility audio", "ms-settings:easeofaccess-audio"),
        new("easeofaccess-closedcaptioning", "Captions", "ms-settings:easeofaccess-closedcaptioning"),
        new("easeofaccess-colorfilter", "Colour filters", "ms-settings:easeofaccess-colorfilter"),
        new("easeofaccess-eyecontrol", "Eye control", "ms-settings:easeofaccess-eyecontrol"),
        new("easeofaccess-hearingaids", "Hearing devices", "ms-settings:easeofaccess-hearingaids"),
        new("easeofaccess-highcontrast", "Contrast themes", "ms-settings:easeofaccess-highcontrast"),
        new("easeofaccess-keyboard", "Accessibility keyboard", "ms-settings:easeofaccess-keyboard"),
        new("easeofaccess-mouse", "Accessibility mouse", "ms-settings:easeofaccess-mouse"),
        new("easeofaccess-mousepointer", "Mouse pointer and touch", "ms-settings:easeofaccess-mousepointer"),
        new("easeofaccess-narrator", "Narrator", "ms-settings:easeofaccess-narrator"),
        new("easeofaccess-speechrecognition", "Accessibility speech", "ms-settings:easeofaccess-speechrecognition"),
        new("easeofaccess-cursor", "Text cursor", "ms-settings:easeofaccess-cursor"),
        new("easeofaccess-visualeffects", "Visual effects", "ms-settings:easeofaccess-visualeffects"),
        new("privacy-location", "Location privacy", "ms-settings:privacy-location"),
        new("privacy-webcam", "Camera privacy", "ms-settings:privacy-webcam"),
        new("privacy-microphone", "Microphone privacy", "ms-settings:privacy-microphone"),
        new("privacy-activityhistory", "Activity history privacy", "ms-settings:privacy-activityhistory"),
        new("privacy-feedback", "Diagnostics and feedback", "ms-settings:privacy-feedback"),
        new("privacy-broadfilesystemaccess", "File system privacy", "ms-settings:privacy-broadfilesystemaccess"),
        new("privacy-voiceactivation", "Voice activation privacy", "ms-settings:privacy-voiceactivation"),
        new("findmydevice", "Find my device", "ms-settings:findmydevice"),
        new("windowsupdate", "Windows Update", "ms-settings:windowsupdate"),
        new("windowsupdate-options", "Windows Update advanced options", "ms-settings:windowsupdate-options"),
        new("windowsupdate-history", "Windows Update history", "ms-settings:windowsupdate-history"),
        new("troubleshoot", "Troubleshoot", "ms-settings:troubleshoot"),
        new("power-menu", "Power user menu", PowerMenu),
        new("screenshot", "Capture with Snipping Tool", "ms-screenclip:"),
        new("volume-up", "Volume up", "key:volume-up"),
        new("volume-down", "Volume down", "key:volume-down"),
        new("mute", "Mute", "key:mute"),
        new("play", "Play or pause", "key:play"),
        new("next", "Next track", "key:next"),
        new("previous", "Previous track", "key:previous"),
        new("sleep", "Sleep options", PowerSettings),
        new("hibernate", "Hibernate options", PowerSettings),
        new("sign-out", "Sign out options", PowerMenu),
        new("restart", "Restart options", PowerMenu),
        new("shut-down", "Shut down options", PowerMenu),
    ]);

    /// <summary>Determines whether a command needs the native desktop revealed before execution.</summary>
    /// <param name="control">The command to inspect.</param>
    /// <returns>Whether the command requires Windows shell surfaces.</returns>
    public static bool RequiresNativeDesktop(SystemControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return WindowsControlLauncher.UsesWindowsKey(control.Target);
    }

    /// <summary>Finds controls whose title, identifier or target contains the query.</summary>
    /// <param name="query">The optional search text.</param>
    /// <returns>The matching catalogue controls.</returns>
    public static IReadOnlyList<SystemControl> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Items;
        }

        var text = query.Trim();
        var results = new List<SystemControl>();
        foreach (var item in Items)
        {
            if (item.Title.Contains(text, StringComparison.OrdinalIgnoreCase)
                || item.Id.Contains(text, StringComparison.OrdinalIgnoreCase)
                || item.Target.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(item);
            }
        }

        return results;
    }

    /// <summary>Hands a command to Windows.</summary>
    /// <param name="id">The catalogue identifier.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static void Execute(string id) => Execute(id, new WindowsControlLauncher());

    /// <summary>Executes only a registered command through the supplied adapter.</summary>
    /// <param name="id">The catalogue identifier.</param>
    /// <param name="launcher">The launch adapter.</param>
    /// <exception cref="ArgumentException">The identifier is empty or unknown.</exception>
    /// <exception cref="ArgumentNullException">The launcher is null.</exception>
    public static void Execute(string id, IControlLauncher launcher)
    {
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        foreach (var item in Items)
        {
            if (!string.Equals(item.Id, id, StringComparison.Ordinal))
            {
                continue;
            }

            launcher.Execute(item);
            return;
        }

        throw new ArgumentException("Unknown control identifier.", nameof(id));
    }
}
