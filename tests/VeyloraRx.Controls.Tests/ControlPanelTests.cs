// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VeyloraRx.Controls.Tests;

/// <summary>Verifies fixed Control Panel destinations and their native arguments.</summary>
public sealed class ControlPanelTests
{
    /// <summary>The successful shell result.</summary>
    private const int Success = 33;

    /// <summary>The shell error boundary.</summary>
    private const int Failure = 32;

    /// <summary>Each registered item launches the expected canonical name and rejects altered targets.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RegisteredPanelsUseFixedCanonicalNames()
    {
        (string Id, string Canonical)[] destinations =
        [
            ("panel-folder-options", "FolderOptions"),
            ("panel-indexing-options", "IndexingOptions"),
            ("panel-credential-manager", "CredentialManager"),
            ("panel-file-history", "FileHistory"),
            ("panel-power-options", "PowerOptions"),
            ("panel-programs-features", "ProgramsAndFeatures"),
            ("panel-network-sharing", "NetworkAndSharingCenter"),
            ("panel-internet-options", "InternetOptions"),
            ("panel-date-time", "DateAndTime"),
            ("panel-region", "RegionAndLanguage"),
            ("panel-keyboard", "Keyboard"),
            ("panel-mouse", "Mouse"),
            ("panel-color-management", "ColorManagement"),
            ("panel-autoplay", "AutoPlay"),
            ("panel-bitlocker", "BitLockerDriveEncryption"),
            ("panel-ease-of-access", "EaseOfAccessCenter"),
        ];
        var calls = new List<(string? Operation, string? Target, string? Arguments, nint Directory, int Show)>();
        var launcher = new WindowsControlLauncher(
            (window, operation, target, parameters, directory, show) =>
            {
                calls.Add((Marshal.PtrToStringUni(operation), Marshal.PtrToStringUni(target),
                    Marshal.PtrToStringUni(parameters), directory, show));
                return Success;
            },
            static (key, scan, flags, extra) => throw new InvalidOperationException("Unexpected keyboard handoff."));
        foreach (var (id, canonical) in destinations)
        {
            SystemControl? control = null;
            var count = 0;
            foreach (var item in SystemControls.Search(id))
            {
                if (item.Id != id)
                {
                    continue;
                }

                control = item;
                count++;
            }

            await Assert.That(count).IsEqualTo(1);
            await Assert.That(control).IsNotNull();
            await Assert.That(control!.Target).IsEqualTo($"panel:Microsoft.{canonical}");
            await Assert.That(SystemControls.RequiresNativeDesktop(control)).IsFalse();
            SystemControls.Execute(id, launcher);
            await Assert.That(calls[^1]).IsEqualTo(("open", Path.Combine(Environment.SystemDirectory, "control.exe"),
                $"/name Microsoft.{canonical}", (nint)0, 1));
            await Assert.That(() => launcher.Execute(control with { Target = $"{control.Target} /page arbitrary" })).Throws<ArgumentException>();
            await Assert.That(() => launcher.Execute(control with { Title = "Unregistered panel" })).Throws<ArgumentException>();
            await Assert.That(() => SystemControls.Execute(control.Target, launcher)).Throws<ArgumentException>();
        }

        await Assert.That(calls.Count).IsEqualTo(destinations.Length);
    }

    /// <summary>Reports a native launch failure to the caller.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task PanelLaunchFailureIsReported()
    {
        var launcher = new WindowsControlLauncher(
            static (window, operation, target, parameters, directory, show) => Failure,
            static (key, scan, flags, extra) => { });
        await Assert.That(() => SystemControls.Execute("panel-folder-options", launcher)).Throws<Win32Exception>();
    }
}
