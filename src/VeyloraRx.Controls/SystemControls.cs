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

    /// <summary>Gets the exact preview prefix used in Windows access and command listings.</summary>
    public static string PreviewPrefix => "id:";

    /// <summary>Gets all available controls.</summary>
    public static IReadOnlyList<SystemControl> Items { get; } = Array.AsReadOnly(
    [
        new("start", "Windows Start", "key:start"),
        new("run", "Run", "key:run"),
        new("search", "Windows Search", "key:search"),
        new("quick-settings", "Windows Quick Settings", "key:quick-settings"),
        new("notification-center", "Windows notifications and calendar", "key:notifications"),
        new("tray-focus", "Windows notification area", "key:tray"),
        new("taskbar-focus", "Focus Windows taskbar apps", "key:taskbar-focus"),
        new("task-view", "Windows Task View", "key:task-view"),
        new("show-desktop", "Show or hide the Windows desktop", "key:show-desktop"),
        new("minimize-all", "Minimize all windows", "key:minimize-all"),
        new("restore-minimized", "Restore minimized windows", "key:restore-minimized"),
        new("file-explorer", "Open Windows File Explorer", "key:file-explorer"),
        new("task-manager", "Task Manager", "key:task-manager"),
        new("native-clipboard", "Windows clipboard history", "key:clipboard"),
        new("cast", "Cast", "key:cast"),
        new("projection", "Projection", "key:projection"),
        new("emoji", "Emoji picker", "key:emoji"),
        new("dictation", "Voice typing", "key:dictation"),
        new("widgets", "Widgets", "key:widgets"),
        new("gamebar", "Xbox Game Bar", "key:gamebar"),
        new("snap-layouts", "Windows Snap layouts", "key:snap"),
        new("accessibility", "Windows Accessibility settings", "key:accessibility"),

        // Fixed accessibility gestures: https://support.microsoft.com/en-us/accessibility/windows/windows-keyboard-shortcuts-for-accessibility
        // Magnifier: https://support.microsoft.com/en-us/accessibility/windows/magnifier/keyboard-shortcuts-for-magnifier
        new("magnifier-zoom-in", "Magnifier zoom in", "key:magnifier-zoom-in"),
        new("magnifier-zoom-out", "Magnifier zoom out", "key:magnifier-zoom-out"),
        new("magnifier-close", "Close Magnifier or release view locks", "key:magnifier-close"),
        new("narrator-toggle", "Toggle Narrator", "key:narrator-toggle"),
        new("on-screen-keyboard", "Toggle On-Screen Keyboard (OSK)", "key:on-screen-keyboard"),

        // Live captions opens with Win+Ctrl+L and may require Windows' first-use setup.
        // https://support.microsoft.com/en-us/accessibility/windows/use-live-captions-to-better-understand-audio
        new("live-captions", "Open live captions", "key:live-captions"),
        new("color-filters-toggle", "Toggle colour filters", "key:color-filters-toggle"),
        new("high-contrast-toggle", "Toggle high contrast", "key:high-contrast-toggle"),
        new("mouse-keys-toggle", "Toggle Mouse Keys", "key:mouse-keys-toggle"),
        new("voice-typing-focus", "Focus voice typing (when open)", "key:voice-typing-focus"),

        // Input selection: https://support.microsoft.com/en-us/accessibility/windows/keyboard-shortcuts-in-windows
        new("input-language-next", "Next language or keyboard layout", "key:input-language-next"),
        new("input-language-previous", "Previous language or keyboard layout", "key:input-language-previous"),
        new("input-option-previous", "Previously selected input option", "key:input-option-previous"),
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

        // Registered Control Panel names. Only these fixed targets can reach control.exe.
        new("panel-folder-options", "File Explorer Options", "panel:Microsoft.FolderOptions"),
        new("panel-indexing-options", "Indexing Options", "panel:Microsoft.IndexingOptions"),
        new("panel-credential-manager", "Credential Manager", "panel:Microsoft.CredentialManager"),
        new("panel-file-history", "File History", "panel:Microsoft.FileHistory"),
        new("panel-power-options", "Power Options", "panel:Microsoft.PowerOptions"),
        new("panel-programs-features", "Programs and Features", "panel:Microsoft.ProgramsAndFeatures"),
        new("panel-network-sharing", "Network and Sharing Center", "panel:Microsoft.NetworkAndSharingCenter"),
        new("panel-internet-options", "Internet Options", "panel:Microsoft.InternetOptions"),
        new("panel-date-time", "Date and Time", "panel:Microsoft.DateAndTime"),
        new("panel-region", "Region", "panel:Microsoft.RegionAndLanguage"),
        new("panel-keyboard", "Keyboard Properties", "panel:Microsoft.Keyboard"),
        new("panel-mouse", "Mouse Properties", "panel:Microsoft.Mouse"),
        new("panel-color-management", "Color Management", "panel:Microsoft.ColorManagement"),
        new("panel-autoplay", "AutoPlay", "panel:Microsoft.AutoPlay"),
        new("panel-bitlocker", "BitLocker Drive Encryption", "panel:Microsoft.BitLockerDriveEncryption"),
        new("panel-ease-of-access", "Ease of Access Center", "panel:Microsoft.EaseOfAccessCenter"),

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
        new("connecteddevices", "Connected devices", "ms-settings:connecteddevices"),
        new("deviceusage", "Device usage preferences", "ms-settings:deviceusage"),
        new("wheel", "Surface Dial and wheel settings", "ms-settings:wheel"),
        new("network", "Network and internet", "ms-settings:network"),
        new("personalization", "Personalization", "ms-settings:personalization"),
        new("accounts", "Accounts", "ms-settings:accounts"),
        new("privacy", "Privacy and security", "ms-settings:privacy"),
        new("privacy-general", "General app privacy", "ms-settings:privacy-general"),
        new("presence", "Presence sensing", "ms-settings:presence"),
        new("recovery", "Recovery", "ms-settings:recovery"),
        new("security", "Open Windows Security", "windowsdefender:"),
        new("windowsdefender", "Windows Security settings", "ms-settings:windowsdefender"),
        new("display", "Display", "ms-settings:display"),
        new("display-advanced", "Advanced display and refresh rate", "ms-settings:display-advanced"),
        new("display-advancedgraphics", "Graphics preferences for apps", "ms-settings:display-advancedgraphics"),
        new("display-advancedgraphics-default", "Default graphics settings", "ms-settings:display-advancedgraphics-default"),
        new("nightlight", "Night light", "ms-settings:nightlight"),
        new("sound", "Sound", "ms-settings:sound"),
        new("sound-devices", "All sound devices", "ms-settings:sound-devices"),
        new("sound-defaultinputproperties", "Default microphone properties", "ms-settings:sound-defaultinputproperties"),
        new("sound-defaultoutputproperties", "Default audio output properties", "ms-settings:sound-defaultoutputproperties"),
        new("apps-volume", "Volume mixer", "ms-settings:apps-volume"),
        new("notifications", "Notifications", "ms-settings:notifications"),
        new("quiethours", "Focus assist and do not disturb", "ms-settings:quiethours"),
        new("quietmomentsscheduled", "Do not disturb schedule", "ms-settings:quietmomentsscheduled"),
        new("quietmomentspresentation", "Do not disturb while duplicating displays", "ms-settings:quietmomentspresentation"),
        new("quietmomentsgame", "Do not disturb while gaming", "ms-settings:quietmomentsgame"),
        new("powersleep", "Power and sleep", PowerSettings),
        new("energyrecommendations", "Energy recommendations", "ms-settings:energyrecommendations"),
        new("batterysaver", "Battery saver", "ms-settings:batterysaver"),
        new("batterysaver-usagedetails", "Battery usage by app", "ms-settings:batterysaver-usagedetails"),
        new("storagesense", "Storage", "ms-settings:storagesense"),
        new("savelocations", "Default save locations", "ms-settings:savelocations"),
        new("storagepolicies", "Storage Sense", "ms-settings:storagepolicies"),
        new("storagerecommendations", "Storage recommendations", "ms-settings:storagerecommendations"),
        new("disksandvolumes", "Disks and volumes", "ms-settings:disksandvolumes"),
        new("deviceencryption", "Device encryption", "ms-settings:deviceencryption"),
        new("multitasking", "Multitasking", "ms-settings:multitasking"),
        new("crossdevice", "Shared experiences across devices", "ms-settings:crossdevice"),
        new("project", "Projecting to this PC", "ms-settings:project"),
        new("clipboard", "Clipboard", "ms-settings:clipboard"),
        new("remotedesktop", "Remote Desktop", "ms-settings:remotedesktop"),
        new("about", "About this PC", "ms-settings:about"),
        new("bluetooth", "Bluetooth", "ms-settings:bluetooth"),
        new("mobile-devices", "Phone Link and mobile devices", "ms-settings:mobile-devices"),
        new("autoplay", "AutoPlay", "ms-settings:autoplay"),
        new("camera", "Cameras", "ms-settings:camera"),
        new("pen", "Pen and Windows Ink", "ms-settings:pen"),
        new("pen-button", "Pen shortcut button", "ms-settings:pen-button"),
        new("devices-touch", "Touch", "ms-settings:devices-touch"),
        new("printers", "Printers and scanners", "ms-settings:printers"),
        new("mousetouchpad", "Mouse", "ms-settings:mousetouchpad"),
        new("devices-touchpad", "Touchpad", "ms-settings:devices-touchpad"),
        new("typing", "Typing", "ms-settings:typing"),
        new("keyboard-advanced", "Advanced keyboard settings", "ms-settings:keyboard-advanced"),
        new("devicestyping-hwkbtextsuggestions", "Hardware keyboard text suggestions", "ms-settings:devicestyping-hwkbtextsuggestions"),
        new("usb", "USB", "ms-settings:usb"),
        new("network-wifi", "Wi-Fi", "ms-settings:network-wifi"),
        new("network-wifisettings", "Manage known Wi-Fi networks", "ms-settings:network-wifisettings"),
        new("network-ethernet", "Ethernet", "ms-settings:network-ethernet"),
        new("network-vpn", "VPN", "ms-settings:network-vpn"),
        new("network-mobilehotspot", "Mobile hotspot", "ms-settings:network-mobilehotspot"),
        new("network-airplanemode", "Airplane mode", "ms-settings:network-airplanemode"),
        new("network-proxy", "Proxy", "ms-settings:network-proxy"),
        new("network-advancedsettings", "Advanced network settings", "ms-settings:network-advancedsettings"),
        new("network-cellular", "Cellular and SIM settings", "ms-settings:network-cellular"),
        new("network-dialup", "Dial-up connections", "ms-settings:network-dialup"),
        new("personalization-background", "Background", "ms-settings:personalization-background"),
        new("colors", "Colours", "ms-settings:colors"),
        new("lockscreen", "Lock screen", "ms-settings:lockscreen"),
        new("fonts", "Fonts", "ms-settings:fonts"),
        new("taskbar", "Taskbar", "ms-settings:taskbar"),
        new("personalization-start", "Start menu settings", "ms-settings:personalization-start"),
        new("personalization-start-places", "Start menu folders", "ms-settings:personalization-start-places"),
        new("personalization-lighting", "Dynamic lighting", "ms-settings:personalization-lighting"),
        new("personalization-textinput", "Text input appearance", "ms-settings:personalization-textinput"),
        new("personalization-textinput-copilot-hardwarekey", "Customise Copilot key", "ms-settings:personalization-textinput-copilot-hardwarekey"),
        new("personalization-touchkeyboard", "Touch keyboard appearance", "ms-settings:personalization-touchkeyboard"),
        new("themes", "Windows themes", "ms-settings:themes"),
        new("appsfeatures", "Installed apps", "ms-settings:appsfeatures"),
        new("defaultapps", "Default apps", "ms-settings:defaultapps"),
        new("appsforwebsites", "Apps for websites", "ms-settings:appsforwebsites"),
        new("videoplayback", "Video playback", "ms-settings:videoplayback"),
        new("startupapps", "Startup apps", "ms-settings:startupapps"),
        new("optionalfeatures", "Optional features", "ms-settings:optionalfeatures"),
        new("yourinfo", "Your info", "ms-settings:yourinfo"),
        new("signinoptions", "Sign-in options", "ms-settings:signinoptions"),
        new("signinoptions-dynamiclock", "Dynamic Lock", "ms-settings:signinoptions-dynamiclock"),
        new("emailandaccounts", "Email and accounts", "ms-settings:emailandaccounts"),
        new("sync", "Windows backup and sync", "ms-settings:sync"),
        new("workplace", "Access work or school", "ms-settings:workplace"),
        new("workplace-provisioning", "Workplace provisioning packages", "ms-settings:workplace-provisioning"),
        new("otherusers", "Other users", "ms-settings:otherusers"),
        new("assignedaccess", "Set up a kiosk", "ms-settings:assignedaccess"),
        new("family-group", "Family group", "ms-settings:family-group"),
        new("dateandtime", "Date and time", "ms-settings:dateandtime"),
        new("regionlanguage", "Language and region", "ms-settings:regionlanguage"),
        new("regionlanguage-jpnime", "Japanese IME settings", "ms-settings:regionlanguage-jpnime"),
        new("regionlanguage-korime", "Korean IME settings", "ms-settings:regionlanguage-korime"),
        new("regionlanguage-bpmfime", "Chinese Bopomofo IME settings", "ms-settings:regionlanguage-bpmfime"),
        new("regionlanguage-cangjieime", "Chinese Cangjie IME settings", "ms-settings:regionlanguage-cangjieime"),
        new("regionlanguage-quickime", "Chinese Quick IME settings", "ms-settings:regionlanguage-quickime"),
        new("regionlanguage-chsime-pinyin", "Chinese Pinyin IME settings", "ms-settings:regionlanguage-chsime-pinyin"),
        new("regionlanguage-chsime-pinyin-domainlexicon", "Chinese Pinyin IME domain dictionaries", "ms-settings:regionlanguage-chsime-pinyin-domainlexicon"),
        new("regionlanguage-chsime-pinyin-keyconfig", "Chinese Pinyin IME key assignments", "ms-settings:regionlanguage-chsime-pinyin-keyconfig"),
        new("regionlanguage-chsime-pinyin-udp", "Chinese Pinyin IME custom phrases", "ms-settings:regionlanguage-chsime-pinyin-udp"),
        new("regionlanguage-chsime-wubi", "Chinese Wubi IME settings", "ms-settings:regionlanguage-chsime-wubi"),
        new("regionlanguage-chsime-wubi-udp", "Chinese Wubi IME custom phrases", "ms-settings:regionlanguage-chsime-wubi-udp"),
        new("regionformatting", "Regional format", "ms-settings:regionformatting"),
        new("speech", "Speech settings", "ms-settings:speech"),
        new("gaming-gamemode", "Game Mode", "ms-settings:gaming-gamemode"),
        new("gaming-fullscreen", "Xbox full-screen mode", "ms-settings:gaming-fullscreen"),
        new("gaming-gamebar", "Game Bar settings", "ms-settings:gaming-gamebar"),
        new("gaming-gamedvr", "Game capture and recording settings", "ms-settings:gaming-gamedvr"),
        new("easeofaccess", "Accessibility settings", "ms-settings:easeofaccess"),
        new("easeofaccess-magnifier", "Magnifier settings", "ms-settings:easeofaccess-magnifier"),
        new("easeofaccess-audio", "Accessibility audio settings", "ms-settings:easeofaccess-audio"),
        new("easeofaccess-closedcaptioning", "Captions settings", "ms-settings:easeofaccess-closedcaptioning"),
        new("easeofaccess-colorfilter", "Colour filters settings", "ms-settings:easeofaccess-colorfilter"),
        new("easeofaccess-eyecontrol", "Eye control settings", "ms-settings:easeofaccess-eyecontrol"),
        new("easeofaccess-hearingaids", "Hearing devices settings", "ms-settings:easeofaccess-hearingaids"),
        new("easeofaccess-highcontrast", "Contrast themes settings", "ms-settings:easeofaccess-highcontrast"),
        new("easeofaccess-keyboard", "Accessibility keyboard settings", "ms-settings:easeofaccess-keyboard"),
        new("easeofaccess-mouse", "Accessibility mouse settings", "ms-settings:easeofaccess-mouse"),
        new("easeofaccess-mousepointer", "Mouse pointer and touch settings", "ms-settings:easeofaccess-mousepointer"),
        new("easeofaccess-narrator", "Narrator settings", "ms-settings:easeofaccess-narrator"),
        new("easeofaccess-speechrecognition", "Accessibility speech settings", "ms-settings:easeofaccess-speechrecognition"),
        new("easeofaccess-cursor", "Text cursor settings", "ms-settings:easeofaccess-cursor"),
        new("easeofaccess-visualeffects", "Visual effects settings", "ms-settings:easeofaccess-visualeffects"),
        new("privacy-location", "Location privacy", "ms-settings:privacy-location"),
        new("privacy-webcam", "Camera privacy", "ms-settings:privacy-webcam"),
        new("privacy-microphone", "Microphone privacy", "ms-settings:privacy-microphone"),
        new("privacy-activityhistory", "Activity history privacy", "ms-settings:privacy-activityhistory"),
        new("privacy-feedback", "Diagnostics and feedback", "ms-settings:privacy-feedback"),
        new("privacy-broadfilesystemaccess", "File system privacy", "ms-settings:privacy-broadfilesystemaccess"),
        new("privacy-voiceactivation", "Voice activation privacy", "ms-settings:privacy-voiceactivation"),
        new("privacy-accountinfo", "Account info privacy", "ms-settings:privacy-accountinfo"),
        new("privacy-appdiagnostics", "App diagnostics privacy", "ms-settings:privacy-appdiagnostics"),
        new("privacy-automaticfiledownloads", "Automatic file downloads privacy", "ms-settings:privacy-automaticfiledownloads"),
        new("privacy-calendar", "Calendar privacy", "ms-settings:privacy-calendar"),
        new("privacy-callhistory", "Call history privacy", "ms-settings:privacy-callhistory"),
        new("privacy-contacts", "Contacts privacy", "ms-settings:privacy-contacts"),
        new("privacy-documents", "Documents folder privacy", "ms-settings:privacy-documents"),
        new("privacy-downloadsfolder", "Downloads folder privacy", "ms-settings:privacy-downloadsfolder"),
        new("privacy-email", "Email privacy", "ms-settings:privacy-email"),
        new("privacy-eyetracker", "Eye tracker privacy", "ms-settings:privacy-eyetracker"),
        new("privacy-graphicscaptureprogrammatic", "App screenshot privacy", "ms-settings:privacy-graphicscaptureprogrammatic"),
        new("privacy-graphicscapturewithoutborder", "Screenshot border privacy", "ms-settings:privacy-graphicscapturewithoutborder"),
        new("privacy-speechtyping", "Inking and typing personalisation", "ms-settings:privacy-speechtyping"),
        new("privacy-messaging", "Messaging privacy", "ms-settings:privacy-messaging"),
        new("privacy-motion", "Motion sensor privacy", "ms-settings:privacy-motion"),
        new("privacy-musiclibrary", "Music library privacy", "ms-settings:privacy-musiclibrary"),
        new("privacy-notifications", "Notification access privacy", "ms-settings:privacy-notifications"),
        new("privacy-customdevices", "Other devices privacy", "ms-settings:privacy-customdevices"),
        new("privacy-phonecalls", "Phone call privacy", "ms-settings:privacy-phonecalls"),
        new("privacy-pictures", "Pictures folder privacy", "ms-settings:privacy-pictures"),
        new("privacy-radios", "Wireless radio privacy", "ms-settings:privacy-radios"),
        new("privacy-speech", "Online speech recognition privacy", "ms-settings:privacy-speech"),
        new("privacy-tasks", "Tasks privacy", "ms-settings:privacy-tasks"),
        new("privacy-videos", "Videos folder privacy", "ms-settings:privacy-videos"),
        new("findmydevice", "Find my device", "ms-settings:findmydevice"),
        new("search-permissions", "Windows Search permissions", "ms-settings:search-permissions"),
        new("search-moredetails", "Windows Search indexing details", "ms-settings:search-moredetails"),
        new("activation", "Windows activation", "ms-settings:activation"),
        new("developers", "Developer settings", "ms-settings:developers"),
        new("windowsupdate", "Windows Update", "ms-settings:windowsupdate"),
        new("windowsinsider", "Windows Insider Program", "ms-settings:windowsinsider"),
        new("windowsupdate-options", "Windows Update advanced options", "ms-settings:windowsupdate-options"),
        new("windowsupdate-history", "Windows Update history", "ms-settings:windowsupdate-history"),
        new("windowsupdate-activehours", "Windows Update active hours", "ms-settings:windowsupdate-activehours"),
        new("windowsupdate-optionalupdates", "Windows Update optional updates", "ms-settings:windowsupdate-optionalupdates"),
        new("windowsupdate-restartoptions", "Windows Update restart options", "ms-settings:windowsupdate-restartoptions"),
        new("delivery-optimization", "Delivery Optimization", "ms-settings:delivery-optimization"),
        new("delivery-optimization-activity", "Delivery Optimization activity", "ms-settings:delivery-optimization-activity"),
        new("delivery-optimization-advanced", "Delivery Optimization advanced options", "ms-settings:delivery-optimization-advanced"),
        new("troubleshoot", "Troubleshoot", "ms-settings:troubleshoot"),

        // Keep existing Settings matches ahead of the additional classic panels.
        new("panel-recovery", "Recovery tools", "panel:Microsoft.Recovery"),
        new("panel-sound", "Sound properties", "panel:Microsoft.Sound"),
        new("panel-storage-spaces", "Storage Spaces", "panel:Microsoft.StorageSpaces"),
        new("panel-sync-center", "Sync Center", "panel:Microsoft.SyncCenter"),
        new("panel-security-maintenance", "Security and Maintenance", "panel:Microsoft.ActionCenter"),
        new("panel-firewall", "Windows Defender Firewall", "panel:Microsoft.WindowsFirewall"),
        new("panel-user-accounts", "User Accounts", "panel:Microsoft.UserAccounts"),
        new("panel-remote-apps", "RemoteApp and Desktop Connections", "panel:Microsoft.RemoteAppAndDesktopConnections"),
        new("panel-mobility", "Windows Mobility Center", "panel:Microsoft.MobilityCenter"),
        new("panel-pen-touch", "Pen and Touch", "panel:Microsoft.PenAndTouch"),
        new("panel-tablet-pc", "Tablet PC Settings", "panel:Microsoft.TabletPCSettings"),
        new("panel-phone-modem", "Phone and Modem", "panel:Microsoft.PhoneAndModem"),

        new("sound-output", "Sound output and volume mixer", "key:sound-output"),
        new("clock-flyout", "Show Windows date and time", "key:clock-flyout"),
        new("quick-assist", "Open Quick Assist", "key:quick-assist"),
        .. WindowsControlLauncher.TaskbarControls,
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

    /// <summary>Resolves one registered control without allocating a substring or launching it.</summary>
    /// <param name="id">Exact catalogue identifier without the prefix.</param>
    /// <returns>The matching control or null.</returns>
    public static SystemControl? FindById(ReadOnlySpan<char> id)
    {
        _ = Lookup.Entries.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(id, out var entry);
        return entry.Control;
    }

    /// <summary>Returns the shortcut displayed for a registered Windows action.</summary>
    /// <param name="id">The exact command identifier.</param>
    /// <returns>The keyboard equivalent, or null if none is registered.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static string? Shortcut(string id) => Lookup.Entries.GetValueOrDefault(id).Label;

    /// <summary>Restricts direct Settings requests to registered Windows Settings targets.</summary>
    /// <param name="id">Exact catalogue identifier.</param>
    /// <returns>Whether the identifier opens a Settings page.</returns>
    public static bool IsSettingsPage(string id) =>
        Lookup.Entries.TryGetValue(id, out var entry) && entry.Control.Target.StartsWith("ms-settings:", StringComparison.Ordinal);

    /// <summary>Matches a trimmed access filter against metadata or a displayed or compact chord.</summary>
    /// <param name="control">The catalogue action.</param>
    /// <param name="query">The search text, such as Win+Space.</param>
    /// <returns>Whether to show the action.</returns>
    public static bool Matches(SystemControl control, string query)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(query);
        if (control.MatchesMetadata(query))
        {
            return true;
        }

        return control.Target.StartsWith("key:", StringComparison.Ordinal)
            && Lookup.Entries.GetValueOrDefault(control.Id).Label is { } chord
            && MatchesChord(chord, query);
    }

    /// <summary>Determines whether a command needs the native desktop revealed before execution.</summary>
    /// <param name="control">The command to inspect.</param>
    /// <returns>Whether the command requires Windows shell surfaces.</returns>
    public static bool RequiresNativeDesktop(SystemControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.Target.StartsWith("key:", StringComparison.Ordinal) && WindowsControlLauncher.UsesWindowsKey(control.Target);
    }

    /// <summary>Finds controls whose title, identifier, target or shortcut contains the query.</summary>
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
            if (Matches(item, text))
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
        if (!Lookup.Entries.TryGetValue(id, out var entry))
        {
            throw new ArgumentException("Unknown control identifier.", nameof(id));
        }

        launcher.Execute(entry.Control);
    }

    /// <summary>Checks every field before a caller-supplied action reaches Windows.</summary>
    /// <param name="control">The candidate command.</param>
    /// <returns>Whether it matches the trusted catalogue entry.</returns>
    internal static bool IsRegistered(SystemControl control) => Lookup.Entries.GetValueOrDefault(control.Id).Control == control;

    /// <summary>Looks up whole key names, or a chord fragment with arbitrary spacing around separators.</summary>
    /// <param name="chord">Registered shortcut as displayed.</param>
    /// <param name="query">Trimmed search text.</param>
    /// <returns>Whether the requested key or sequence is present.</returns>
    private static bool MatchesChord(ReadOnlySpan<char> chord, ReadOnlySpan<char> query)
    {
        var split = query.IndexOf('+');
        if (split < 0)
        {
            foreach (var range in chord.Split('+'))
            {
                if (chord[range].Trim().Equals(query, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        // Anchor the fragment on each real separator. No buffer depends on pasted input.
        while (chord.IndexOf('+') is >= 0 and var separator)
        {
            if (chord[..separator].TrimEnd().EndsWith(query[..split].TrimEnd(), StringComparison.OrdinalIgnoreCase)
                && MatchesTail(chord[(separator + 1)..], query[(split + 1)..]))
            {
                return true;
            }

            chord = chord[(separator + 1)..];
        }

        return false;
    }

    /// <summary>Matches complete intervening keys and allows the user to finish typing the last key.</summary>
    /// <param name="chord">The remaining registered keys.</param>
    /// <param name="query">The remaining search fragment.</param>
    /// <returns>Whether all subsequent keys match in order.</returns>
    private static bool MatchesTail(ReadOnlySpan<char> chord, ReadOnlySpan<char> query)
    {
        while (query.IndexOf('+') is >= 0 and var split)
        {
            var separator = chord.IndexOf('+');
            if (separator < 0 || !chord[..separator].Trim().Equals(query[..split].Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            chord = chord[(separator + 1)..];
            query = query[(split + 1)..];
        }

        return chord.TrimStart().StartsWith(query.TrimStart(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Defers shortcut resolution for callers that only enumerate the catalogue.</summary>
    private static class Lookup
    {
        /// <summary>Initializes the ordinal command lookup exactly once.</summary>
        static Lookup()
        {
            var items = Items;
            Entries = [with(items.Count, StringComparer.Ordinal)];
            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                Entries.Add(item.Id, (item, WindowsControlLauncher.Shortcut(item.Target)));
            }
        }

        /// <summary>Gets registered commands and their shortcut labels.</summary>
        internal static Dictionary<string, (SystemControl Control, string? Label)> Entries { get; }
    }
}
