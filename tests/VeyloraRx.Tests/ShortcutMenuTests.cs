// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises native sibling shortcut creation through both file context menus.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Creates shortcuts without changing their targets or replacing a conflict.</summary>
    /// <param name="compact">Whether to use the compact file surface.</param>
    /// <param name="folder">Whether the selected item is a directory.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(false, true)]
    public async Task FileContextCreatesSiblingShortcut(bool compact, bool folder)
    {
        var trace = await SessionTrace(() => TraceSiblingShortcut(compact, folder));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Uses real shell-link output and the existing transfer completion boundary.</summary>
    /// <param name="compact">Whether to use the compact file surface.</param>
    /// <param name="folder">Whether to select a directory.</param>
    /// <returns>Observed menu, worker, target and conflict behavior.</returns>
    private static List<string> TraceSiblingShortcut(bool compact, bool folder)
    {
        using var fixture = new FilesFixture();
        const uint Disabled = 3;
        const string Contents = "preserved folder contents";
        var row = folder ? 0 : 1;
        var target = folder ? fixture.Child : fixture.File;
        var original = File.ReadAllBytes(fixture.File);
        var marker = Path.Combine(fixture.Child, "Preserved.txt");
        File.WriteAllText(marker, Contents);
        var shortcut = Path.Combine(fixture.Data, $"{Path.GetFileName(target)} - Shortcut.lnk");
        var host = fixture.Host;
        using var browser = compact ? null : host.OpenExplorer(fixture.Data);
        if (compact)
        {
            fixture.Open();
            host.Navigate(fixture.Data);
            fixture.Wait(InitialFileCount);
        }
        else
        {
            WaitBrowser(fixture, browser!, InitialFileCount);
        }

        var owner = compact ? host.Panel : browser!.Window;
        var list = compact ? fixture.List : GetDlgItem(owner, Desktop.FolderList);
        var trace = new List<string>();
        fixture.Popup = (menu, _, _, _) =>
        {
            trace.Add(((GetMenuState(menu, Desktop.CreateShortcut, 0) & Disabled) == 0).ToString());
            return Desktop.CreateShortcut;
        };
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, row);
        var previous = host.FileOperation;
        _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
        trace.Add((!ReferenceEquals(previous, host.FileOperation)).ToString());
        fixture.Complete();
        var bytes = File.ReadAllBytes(shortcut);
        trace.Add(ValidLink(bytes).ToString());
        trace.Add((File.ReadAllBytes(fixture.File).SequenceEqual(original) && File.ReadAllText(marker) == Contents).ToString());
        trace.Add((fixture.Model.Alerts.Count + fixture.OpenWithRequests.Count + fixture.Launches.Count == 0).ToString());

        if (compact)
        {
            fixture.Wait(InitialFileCount + 1);
        }
        else
        {
            WaitBrowser(fixture, browser!, InitialFileCount + 1);
        }

        fixture.Popup = static (_, _, _, _) => Desktop.CreateShortcut;
        _ = SendMessage(list, SetBrowserSelection, 0, -1);
        _ = SendMessage(list, SetBrowserSelection, 1, row);
        _ = SendMessage(owner, Desktop.FileContextMessage, (nuint)list, -1);
        fixture.Complete();
        trace.Add((File.ReadAllBytes(shortcut).SequenceEqual(bytes)).ToString());
        trace.Add((fixture.Model.Alerts.Count == 1).ToString());
        return trace;
    }

    /// <summary>Checks the size field in the persisted shell link header.</summary>
    /// <param name="data">Saved shortcut bytes.</param>
    /// <returns>Whether the expected header and additional data are present.</returns>
    private static bool ValidLink(byte[] data)
    {
        const int Header = 76;
        return data.Length > Header && System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data) == Header;
    }
}
