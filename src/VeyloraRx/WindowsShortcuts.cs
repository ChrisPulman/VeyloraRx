// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Provides the Fluent icon and keyboard equivalent for each Windows shell handoff.</summary>
internal static class WindowsShortcuts
{
    /// <summary>Provides shared symbols for settings and commands without a loaded application icon.</summary>
    private static readonly Dictionary<string, string> ControlIcons = new(Controls.SystemControls.Items.Count, StringComparer.Ordinal)
    {
        ["start"] = "\uE8A9",
        ["run"] = "\uE756",
        ["search"] = TileText.Search,
        ["quick-settings"] = "\uE9E9",
        ["notification-center"] = "\uE91C",
        ["tray-focus"] = "\uE70E",
        ["task-view"] = TileText.Desktops,
        ["show-desktop"] = "\uE7F4",
        ["minimize-all"] = "\uE921",
        ["restore-minimized"] = "\uE923",
        ["file-explorer"] = "\uE8B7",
        ["native-clipboard"] = "\uE77F",
        ["cast"] = "\uE703",
        ["projection"] = "\uE7F4",
        ["emoji"] = "\uE76E",
        ["dictation"] = "\uE720",
        ["widgets"] = TileText.Layout,
        ["gamebar"] = "\uE7FC",
        ["snap-layouts"] = "\uE89A",
        ["accessibility"] = "\uE776",
        ["magnifier-zoom-in"] = "\uE8A3",
        ["magnifier-zoom-out"] = "\uE71F",
        ["magnifier-close"] = "\uE711",
        ["narrator-toggle"] = "\uED4D",
        ["on-screen-keyboard"] = "\uE92E",
        ["live-captions"] = "\uE7F0",
        ["color-filters-toggle"] = "\uE790",
        ["voice-typing-focus"] = "\uE720",
        ["input-language-next"] = "\uE775",
        ["input-language-previous"] = "\uE775",
        ["input-option-previous"] = "\uE775",
        ["taskbar-focus"] = "\uE718",
        ["sound-output"] = "\uE995",
        ["clock-flyout"] = "\uE917",
        ["quick-assist"] = "\uE90F",
        ["power-menu"] = "\uE7E8",
        ["sign-out"] = "\uE8AC",
        ["restart"] = "\uE777",
        ["shut-down"] = "\uE7E8",
        ["this-pc"] = "\uE770",
        ["downloads"] = "\uE896",
        ["documents"] = "\uE8A5",
        ["pictures"] = "\uE91B",
        ["videos"] = "\uE714",
        ["music"] = "\uE8D6",
        ["desktop"] = "\uE7F4",
        ["recycle-bin"] = "\uE74D",
        ["network-folder"] = "\uE968",
        ["panel-folder-options"] = "\uE8B7",
        ["panel-indexing-options"] = "\uE721",
        ["panel-credential-manager"] = "\uE8D7",
        ["panel-file-history"] = "\uE81C",
        ["panel-power-options"] = "\uE7E8",
        ["panel-programs-features"] = "\uE8FD",
        ["panel-network-sharing"] = "\uE968",
        ["panel-internet-options"] = "\uE774",
        ["panel-date-time"] = "\uE917",
        ["panel-region"] = "\uE909",
        ["panel-keyboard"] = "\uE92E",
        ["panel-mouse"] = "\uE962",
        ["panel-color-management"] = "\uE790",
        ["panel-autoplay"] = "\uE768",
        ["panel-bitlocker"] = "\uE72E",
        ["panel-ease-of-access"] = "\uE776",
        ["control-panel"] = "\uE9E9",
        ["apps-folder"] = "\uE71D",
        ["windows-tools"] = "\uE90F",
        ["network-connections"] = "\uE968",
        ["printers-folder"] = "\uE749",
        ["fonts-folder"] = "\uE8D2",
        ["libraries"] = "\uE8F1",
        ["profile"] = "\uE77B",
        ["recent-items"] = "\uE81C",
        ["send-to"] = "\uE724",
        ["startup-folder"] = "\uE8E5",
        ["task-manager"] = "\uE9D9",
        ["high-contrast-toggle"] = "\uE7A1",
        ["mouse-keys-toggle"] = "\uE962",
        ["device-manager"] = "\uE772",
        ["services"] = "\uE713",
        ["event-viewer"] = "\uE81C",
        ["disk-management"] = "\uE958",
        ["computer-management"] = "\uE770",
        ["user-certificates"] = "\uE77B",
        ["computer-certificates"] = "\uE83D",
        ["task-scheduler"] = "\uE917",
        ["system-information"] = "\uE946",
        ["resource-monitor"] = "\uE9D9",
        ["directx-diagnostics"] = "\uE7F4",
        ["settings"] = "\uE713",
        ["system"] = "\uE770",
        ["devices"] = "\uE772",
        ["connecteddevices"] = "\uE772",
        ["deviceusage"] = "\uE772",
        ["wheel"] = "\uE772",
        ["network"] = "\uE968",
        ["personalization"] = "\uE771",
        ["accounts"] = "\uE716",
        ["privacy"] = "\uE72E",
        ["privacy-general"] = "\uE72E",
        ["presence"] = "\uE72E",
        ["recovery"] = "\uE777",
        ["security"] = "\uE83D",
        ["windowsdefender"] = "\uE83D",
        ["display"] = "\uE7F4",
        ["display-advanced"] = "\uE7F4",
        ["display-advancedgraphics"] = "\uE7F4",
        ["display-advancedgraphics-default"] = "\uE713",
        ["nightlight"] = "\uE708",
        ["sound"] = "\uE767",
        ["sound-devices"] = "\uE995",
        ["sound-defaultinputproperties"] = "\uE720",
        ["sound-defaultoutputproperties"] = "\uE995",
        ["apps-volume"] = "\uE9E9",
        ["notifications"] = "\uE91C",
        ["quiethours"] = "\uE708",
        ["quietmomentsscheduled"] = "\uE823",
        ["quietmomentspresentation"] = "\uE7F4",
        ["quietmomentsgame"] = "\uE7FC",
        ["powersleep"] = "\uE7E8",
        ["energyrecommendations"] = "\uE945",
        ["batterysaver"] = "\uEBA0",
        ["batterysaver-usagedetails"] = "\uEBA0",
        ["storagesense"] = "\uE965",
        ["savelocations"] = "\uE792",
        ["storagepolicies"] = "\uE8B7",
        ["storagerecommendations"] = "\uE74D",
        ["disksandvolumes"] = "\uE958",
        ["deviceencryption"] = "\uE72E",
        ["multitasking"] = "\uEE50",
        ["crossdevice"] = "\uE8B7",
        ["project"] = "\uE703",
        ["clipboard"] = "\uE77F",
        ["remotedesktop"] = "\uE8AF",
        ["about"] = "\uE946",
        ["bluetooth"] = "\uE702",
        ["mobile-devices"] = "\uE8EA",
        ["autoplay"] = "\uE768",
        ["camera"] = "\uE722",
        ["pen"] = "\uE70F",
        ["pen-button"] = "\uE70F",
        ["devices-touch"] = "\uE741",
        ["printers"] = "\uE749",
        ["mousetouchpad"] = "\uE962",
        ["devices-touchpad"] = "\uEFA5",
        ["typing"] = "\uE92E",
        ["keyboard-advanced"] = "\uE92E",
        ["devicestyping-hwkbtextsuggestions"] = "\uE92E",
        ["usb"] = "\uE88E",
        ["network-wifi"] = "\uE701",
        ["network-wifisettings"] = "\uE701",
        ["network-ethernet"] = "\uE839",
        ["network-vpn"] = "\uE705",
        ["network-mobilehotspot"] = "\uE701",
        ["network-airplanemode"] = "\uE709",
        ["network-proxy"] = "\uE71B",
        ["network-advancedsettings"] = "\uE839",
        ["network-cellular"] = "\uE774",
        ["network-dialup"] = "\uE717",
        ["personalization-background"] = "\uE8B9",
        ["colors"] = "\uE790",
        ["lockscreen"] = "\uE72E",
        ["fonts"] = "\uE8D2",
        ["taskbar"] = "\uE718",
        ["personalization-start"] = "\uE8A9",
        ["personalization-start-places"] = "\uE8B7",
        ["personalization-lighting"] = "\uE706",
        ["personalization-textinput"] = "\uE92E",
        ["personalization-textinput-copilot-hardwarekey"] = "\uE92E",
        ["personalization-touchkeyboard"] = "\uE92E",
        ["themes"] = "\uE790",
        ["appsfeatures"] = "\uE71D",
        ["defaultapps"] = "\uE73E",
        ["appsforwebsites"] = "\uE774",
        ["videoplayback"] = "\uE714",
        ["startupapps"] = "\uE7E8",
        ["optionalfeatures"] = "\uE710",
        ["yourinfo"] = "\uE779",
        ["signinoptions"] = "\uE928",
        ["signinoptions-dynamiclock"] = "\uE928",
        ["emailandaccounts"] = "\uE715",
        ["sync"] = "\uE895",
        ["workplace"] = "\uE821",
        ["workplace-provisioning"] = "\uE821",
        ["otherusers"] = "\uE716",
        ["assignedaccess"] = "\uE7F4",
        ["family-group"] = "\uE716",
        ["dateandtime"] = "\uE917",
        ["regionlanguage"] = "\uE775",
        ["regionlanguage-jpnime"] = "\uE775",
        ["regionlanguage-korime"] = "\uE775",
        ["regionlanguage-bpmfime"] = "\uE775",
        ["regionlanguage-cangjieime"] = "\uE775",
        ["regionlanguage-quickime"] = "\uE775",
        ["regionlanguage-chsime-pinyin"] = "\uE775",
        ["regionlanguage-chsime-pinyin-domainlexicon"] = "\uE775",
        ["regionlanguage-chsime-pinyin-keyconfig"] = "\uE775",
        ["regionlanguage-chsime-pinyin-udp"] = "\uE775",
        ["regionlanguage-chsime-wubi"] = "\uE775",
        ["regionlanguage-chsime-wubi-udp"] = "\uE775",
        ["regionformatting"] = "\uE774",
        ["speech"] = "\uE720",
        ["gaming-gamemode"] = "\uE7FC",
        ["gaming-fullscreen"] = "\uE7FC",
        ["gaming-gamebar"] = "\uE7FC",
        ["gaming-gamedvr"] = "\uE714",
        ["easeofaccess"] = "\uE776",
        ["easeofaccess-magnifier"] = "\uE8A3",
        ["easeofaccess-audio"] = "\uE767",
        ["easeofaccess-closedcaptioning"] = "\uE7F0",
        ["easeofaccess-colorfilter"] = "\uE790",
        ["easeofaccess-eyecontrol"] = "\uF19D",
        ["easeofaccess-hearingaids"] = "\uE7F6",
        ["easeofaccess-highcontrast"] = "\uE7A1",
        ["easeofaccess-keyboard"] = "\uE92E",
        ["easeofaccess-mouse"] = "\uE962",
        ["easeofaccess-mousepointer"] = "\uE747",
        ["easeofaccess-narrator"] = "\uED4D",
        ["easeofaccess-speechrecognition"] = "\uE720",
        ["easeofaccess-cursor"] = "\uF1BB",
        ["easeofaccess-visualeffects"] = "\uE794",
        ["privacy-location"] = "\uE707",
        ["privacy-webcam"] = "\uE722",
        ["privacy-microphone"] = "\uE720",
        ["privacy-activityhistory"] = "\uE81C",
        ["privacy-feedback"] = "\uE939",
        ["privacy-broadfilesystemaccess"] = "\uE8B7",
        ["privacy-voiceactivation"] = "\uE7F5",
        ["privacy-accountinfo"] = "\uE77B",
        ["privacy-appdiagnostics"] = "\uE9D9",
        ["privacy-automaticfiledownloads"] = "\uE896",
        ["privacy-calendar"] = "\uE787",
        ["privacy-callhistory"] = "\uE81C",
        ["privacy-contacts"] = "\uE716",
        ["privacy-documents"] = "\uE8A5",
        ["privacy-downloadsfolder"] = "\uE896",
        ["privacy-email"] = "\uE715",
        ["privacy-eyetracker"] = "\uE7B3",
        ["privacy-graphicscaptureprogrammatic"] = "\uE722",
        ["privacy-graphicscapturewithoutborder"] = "\uE8C6",
        ["privacy-speechtyping"] = "\uE70F",
        ["privacy-messaging"] = "\uE8BD",
        ["privacy-motion"] = "\uE7C2",
        ["privacy-musiclibrary"] = "\uE8D6",
        ["privacy-notifications"] = "\uE91C",
        ["privacy-customdevices"] = "\uE772",
        ["privacy-phonecalls"] = "\uE717",
        ["privacy-pictures"] = "\uE91B",
        ["privacy-radios"] = "\uE701",
        ["privacy-speech"] = "\uE720",
        ["privacy-tasks"] = "\uE9D5",
        ["privacy-videos"] = "\uE714",
        ["findmydevice"] = "\uE707",
        ["search-permissions"] = "\uE721",
        ["search-moredetails"] = "\uE721",
        ["activation"] = "\uE8D7",
        ["developers"] = "\uE943",
        ["windowsupdate"] = "\uF0C5",
        ["windowsinsider"] = "\uF0C5",
        ["windowsupdate-options"] = "\uE713",
        ["windowsupdate-history"] = "\uE81C",
        ["windowsupdate-activehours"] = "\uE823",
        ["windowsupdate-optionalupdates"] = "\uE896",
        ["windowsupdate-restartoptions"] = "\uE777",
        ["delivery-optimization"] = "\uE896",
        ["delivery-optimization-activity"] = "\uE9D9",
        ["delivery-optimization-advanced"] = "\uE713",
        ["troubleshoot"] = "\uEA6B",
        ["screenshot"] = "\uE8C6",
        [OutputReading.Switch] = "\uE720",
        ["volume-up"] = "\uE995",
        ["volume-down"] = "\uE993",
        ["mute"] = "\uE74F",
        ["play"] = "\uE768",
        ["next"] = "\uE893",
        ["previous"] = "\uE892",
        ["sleep"] = "\uE708",
        ["hibernate"] = "\uE7E8",
    };

    /// <summary>Short CLI names mapped to approved Control Panel commands.</summary>
    private static readonly Dictionary<string, string> PanelIds = [with(StringComparer.Ordinal)];

    /// <summary>Initializes static members of the <see cref="WindowsShortcuts"/> class.</summary>
    static WindowsShortcuts()
    {
        foreach (var item in Controls.SystemControls.Items)
        {
            const string PanelPrefix = "panel-";
            if (item.Id.StartsWith(PanelPrefix, StringComparison.Ordinal))
            {
                PanelIds.Add(item.Id[PanelPrefix.Length..], item.Id);
                continue;
            }

            var prefix = item.Id.AsSpan(0, item.Id.LastIndexOf('-') + 1);
            var symbol = prefix switch
            {
                "jump-list-" => "\uE8FD",
                "taskbar-open-" => "\uE8A7",
                "taskbar-new-" => "\uE710",
                "taskbar-last-" => "\uE7C4",
                "taskbar-admin-" => "\uEA18",
                _ => null,
            };
            if (symbol is not null)
            {
                ControlIcons.Add(item.Id, symbol);
            }
        }
    }

    /// <summary>Gets the registered Control Panel commands indexed by short name.</summary>
    internal static IReadOnlyDictionary<string, string> Panels => PanelIds;

    /// <summary>Gets the registered Explorer parsing names for background icon extraction.</summary>
    internal static IReadOnlyDictionary<string, string> Folders { get; } = GetTargets("shell:", false);

    /// <summary>Gets fixed parsing names used only by the icon worker. Panel icons are not folder commands.</summary>
    internal static IReadOnlyDictionary<string, string> ShellIcons { get; } = new Dictionary<string, string>(Folders, StringComparer.Ordinal)
    {
        ["panel-folder-options"] = "shell:::{6DFD7C5C-2451-11D3-A299-00C04F8EF6AF}",
        ["panel-indexing-options"] = "shell:::{87D66A43-7B11-4A28-9811-C86EE395ACF7}",
        ["panel-credential-manager"] = "shell:::{1206F5F1-0569-412C-8FEC-3204630DFB70}",
        ["panel-file-history"] = "shell:::{F6B6E965-E9B2-444B-9286-10C9152EDBC5}",
        ["panel-power-options"] = "shell:::{025A5937-A6BE-4686-A844-36FE4BEC8B6D}",
        ["panel-programs-features"] = "shell:::{7B81BE6A-CE2B-4676-A29E-EB907A5126C5}",
        ["panel-network-sharing"] = "shell:::{8E908FC9-BECC-40F6-915B-F4CA0E70D03D}",
        ["panel-internet-options"] = "shell:::{A3DD4F92-658A-410F-84FD-6FBBBEF2FFFE}",
        ["panel-date-time"] = "shell:::{E2E7934B-DCE5-43C4-9576-7FE4F75E7480}",
        ["panel-region"] = "shell:::{62D8ED13-C9D0-4CE8-A914-47DD628FB1B0}",
        ["panel-keyboard"] = "shell:::{725BE8F7-668E-4C7B-8F90-46BDB0936430}",
        ["panel-mouse"] = "shell:::{6C8EEC18-8D75-41B2-A177-8831D59D2D50}",
        ["panel-color-management"] = "shell:::{B2C761C6-29BC-4F19-9251-E6195265BAF1}",
        ["panel-autoplay"] = "shell:::{9C60DE1E-E5FC-40F4-A487-460851A8D915}",
        ["panel-bitlocker"] = "shell:::{D9EF8727-CAC2-4E60-809E-86F80A666C91}",
        ["panel-ease-of-access"] = "shell:::{D555645E-D4F8-4C29-A827-D93C859C4F2A}",
    };

    /// <summary>Gets local console and application paths for the background icon cache.</summary>
    internal static IReadOnlyDictionary<string, string> Tools { get; } = GetTargets("native:", true);

    /// <summary>Looks up a Windows control symbol without allocating a new string during paint.</summary>
    /// <param name="id">The catalogue identity.</param>
    /// <returns>The corresponding symbol, or null for a non-catalogue item.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? ControlIcon(string id) => ControlIcons.GetValueOrDefault(id);

    /// <summary>Resolves the icon for a Windows command.</summary>
    /// <param name="id">The catalogue identity.</param>
    /// <returns>A Fluent glyph.</returns>
    internal static string Icon(string id) => ControlIcon(id) ?? TileText.Windows;

    /// <summary>Shows the actual keyboard shortcut beside a Windows action.</summary>
    /// <param name="row">The item being painted.</param>
    /// <returns>The shortcut, or the ordinary action label.</returns>
    internal static string Badge(in Tile row) =>
        row.Verb is ShellModel.NativeVerb or "control" && Controls.SystemControls.Shortcut(row.Target) is { } shortcut ? shortcut : TileText.Action(row);

    /// <summary>Indexes registered shell destinations once per process.</summary>
    /// <param name="prefix">The registered source scheme.</param>
    /// <param name="local">Resolve a system directory file instead of a shell parsing name.</param>
    /// <returns>Control identifiers and registered targets.</returns>
    private static Dictionary<string, string> GetTargets(string prefix, bool local)
    {
        var folders = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in Controls.SystemControls.Items)
        {
            if (item.Target.StartsWith(prefix, StringComparison.Ordinal))
            {
                folders.Add(item.Id, local ? Path.Combine(Environment.SystemDirectory, item.Target[prefix.Length..]) : item.Target);
            }
        }

        return folders;
    }
}
