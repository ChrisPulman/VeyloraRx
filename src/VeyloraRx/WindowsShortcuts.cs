// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Provides the Fluent icon and keyboard equivalent for each Windows shell handoff.</summary>
internal static class WindowsShortcuts
{
    /// <summary>Groups the aliases for the Windows power user menu.</summary>
    private const string PowerChord = "Win + X";

    /// <summary>Reserves the non-shell portion of the catalogue without intermediate resizes.</summary>
    private const int ControlCount = 126;

    /// <summary>Keeps display strings shared across every paint pass.</summary>
    private static readonly Dictionary<string, (string Icon, string Gesture)> Labels = new(StringComparer.Ordinal)
    {
        ["start"] = ("\uE8A9", "Win"),
        ["run"] = ("\uE756", "Win + R"),
        ["search"] = (TileText.Search, "Win + S"),
        ["quick-settings"] = ("\uE9E9", "Win + A"),
        ["notification-center"] = ("\uE91C", "Win + N"),
        ["tray-focus"] = ("\uE70E", "Win + B"),
        ["task-view"] = (TileText.Desktops, "Win + Tab"),
        ["native-clipboard"] = ("\uE77F", "Win + V"),
        ["cast"] = ("\uE703", "Win + K"),
        ["projection"] = ("\uE7F4", "Win + P"),
        ["emoji"] = ("\uE76E", "Win + ."),
        ["dictation"] = ("\uE720", "Win + H"),
        ["widgets"] = (TileText.Layout, "Win + W"),
        ["gamebar"] = ("\uE7FC", "Win + G"),
        ["snap-layouts"] = ("\uE89A", "Win + Z"),
        ["accessibility"] = ("\uE776", "Win + U"),
        ["power-menu"] = ("\uE7E8", PowerChord),
        ["sign-out"] = ("\uE8AC", PowerChord),
        ["restart"] = ("\uE777", PowerChord),
        ["shut-down"] = ("\uE7E8", PowerChord),
    };

    /// <summary>Provides shared symbols for settings and commands without a loaded application icon.</summary>
    private static readonly Dictionary<string, string> ControlIcons = new(ControlCount, StringComparer.Ordinal)
    {
        ["this-pc"] = "\uE770",
        ["downloads"] = "\uE896",
        ["documents"] = "\uE8A5",
        ["pictures"] = "\uE91B",
        ["videos"] = "\uE714",
        ["music"] = "\uE8D6",
        ["desktop"] = "\uE7F4",
        ["recycle-bin"] = "\uE74D",
        ["network-folder"] = "\uE968",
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
        ["network"] = "\uE968",
        ["personalization"] = "\uE771",
        ["accounts"] = "\uE716",
        ["privacy"] = "\uE72E",
        ["recovery"] = "\uE777",
        ["security"] = "\uE83D",
        ["display"] = "\uE7F4",
        ["nightlight"] = "\uE708",
        ["sound"] = "\uE767",
        ["apps-volume"] = "\uE9E9",
        ["notifications"] = "\uE91C",
        ["powersleep"] = "\uE7E8",
        ["storagesense"] = "\uE965",
        ["savelocations"] = "\uE792",
        ["storagepolicies"] = "\uE8B7",
        ["storagerecommendations"] = "\uE74D",
        ["disksandvolumes"] = "\uE958",
        ["deviceencryption"] = "\uE72E",
        ["multitasking"] = "\uEE50",
        ["project"] = "\uE703",
        ["clipboard"] = "\uE77F",
        ["remotedesktop"] = "\uE8AF",
        ["about"] = "\uE946",
        ["bluetooth"] = "\uE702",
        ["autoplay"] = "\uE768",
        ["camera"] = "\uE722",
        ["pen"] = "\uE70F",
        ["devices-touch"] = "\uE741",
        ["printers"] = "\uE749",
        ["mousetouchpad"] = "\uE962",
        ["devices-touchpad"] = "\uEFA5",
        ["typing"] = "\uE92E",
        ["usb"] = "\uE88E",
        ["network-wifi"] = "\uE701",
        ["network-ethernet"] = "\uE839",
        ["network-vpn"] = "\uE705",
        ["network-mobilehotspot"] = "\uE701",
        ["network-airplanemode"] = "\uE709",
        ["network-proxy"] = "\uE71B",
        ["personalization-background"] = "\uE8B9",
        ["colors"] = "\uE790",
        ["lockscreen"] = "\uE72E",
        ["fonts"] = "\uE8D2",
        ["taskbar"] = "\uE718",
        ["appsfeatures"] = "\uE71D",
        ["defaultapps"] = "\uE73E",
        ["startupapps"] = "\uE7E8",
        ["optionalfeatures"] = "\uE710",
        ["yourinfo"] = "\uE779",
        ["signinoptions"] = "\uE928",
        ["emailandaccounts"] = "\uE715",
        ["sync"] = "\uE895",
        ["dateandtime"] = "\uE917",
        ["regionlanguage"] = "\uE775",
        ["gaming-gamemode"] = "\uE7FC",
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
        ["findmydevice"] = "\uE707",
        ["windowsupdate"] = "\uF0C5",
        ["windowsupdate-options"] = "\uE713",
        ["windowsupdate-history"] = "\uE81C",
        ["troubleshoot"] = "\uEA6B",
        ["screenshot"] = "\uE8C6",
        ["volume-up"] = "\uE995",
        ["volume-down"] = "\uE993",
        ["mute"] = "\uE74F",
        ["play"] = "\uE768",
        ["next"] = "\uE893",
        ["previous"] = "\uE892",
        ["sleep"] = "\uE708",
        ["hibernate"] = "\uE7E8",
    };

    /// <summary>Gets the registered Explorer parsing names for background icon extraction.</summary>
    internal static IReadOnlyDictionary<string, string> Folders { get; } = GetTargets("shell:", false);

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
    internal static string Icon(string id) => Labels.TryGetValue(id, out var label) ? label.Icon : TileText.Windows;

    /// <summary>Shows the actual keyboard shortcut beside a Windows action.</summary>
    /// <param name="row">The item being painted.</param>
    /// <returns>The shortcut, or the ordinary action label.</returns>
    internal static string Badge(in Tile row) =>
        row.Verb == ShellModel.NativeVerb && Labels.TryGetValue(row.Target, out var label) ? label.Gesture : TileText.Action(row);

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
