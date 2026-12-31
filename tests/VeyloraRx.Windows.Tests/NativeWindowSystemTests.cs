// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies native decisions with simulated system calls.</summary>
public sealed partial class NativeWindowSystemTests
{
    /// <summary>Defines tool-window style.</summary>
    private const long ToolStyle = 0x80;

    /// <summary>Defines an explicit task window style.</summary>
    private const long AppStyle = 0x40000;

    /// <summary>Defines the left half width of an odd work area.</summary>
    private const int LeftWidth = 100;

    /// <summary>Defines the right half width of an odd work area.</summary>
    private const int RightWidth = 101;

    /// <summary>Defines the entire work area width.</summary>
    private const int FullWidth = 201;

    /// <summary>Defines the entire work area height.</summary>
    private const int FullHeight = 250;

    /// <summary>Defines a minimized state.</summary>
    private const int Minimized = 1;

    /// <summary>Defines a deliberately invalid unaligned window handle.</summary>
    private const int InvalidWindow = -42;

    /// <summary>Checks native import failure contracts without targeting any real window.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChecksNativeFailureContracts()
    {
        var failures = ProbeInvalidWindow();
        foreach (var result in failures)
        {
            await Assert.That(result).IsEqualTo(0);
        }

        var monitor = ReadMonitor();
        await Assert.That(monitor.Size != 0).IsTrue();
        await Assert.That(monitor.Monitor.Right > monitor.Monitor.Left).IsTrue();
        await Assert.That(monitor.Work.Bottom > monitor.Work.Top).IsTrue();
        await Assert.That(monitor.Flags <= 1).IsTrue();
    }

    /// <summary>Checks task visibility and identity filters.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FiltersTasks()
    {
        var api = new FakeNativeApi();
        var system = new NativeWindowSystem(api);
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(1);
        await Assert.That(system.ReadWindows(1).Count).IsEqualTo(0);
        api.Visible = 0;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.Visible = 1;
        api.Shell = 1;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.Shell = 0;
        api.Owner = 1;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.Owner = 0;
        api.Style = ToolStyle;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.Style = AppStyle | ToolStyle;
        api.Owner = 1;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(1);
        api.Style = 0;
        api.Owner = 0;
        api.Cloaked = 1;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.DwmResult = -1;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(1);
        api.Cloaked = 0;
        api.CaptionLength = 0;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.CaptionLength = 1;
        api.Caption = string.Empty;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.Caption = " ";
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.Caption = "E";
        api.ProcessId = 0;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
        api.ProcessId = (uint)Environment.ProcessId;
        await Assert.That(system.ReadWindows(0).Count).IsEqualTo(0);
    }

    /// <summary>Checks optional identity and caption failures.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReadsIdentity()
    {
        var api = new FakeNativeApi();
        var system = new NativeWindowSystem(api);
        var item = system.ReadWindows(0)[0];
        await Assert.That(item.ApplicationId).IsEqualTo(api.Identity);
        await Assert.That(item.ExecutablePath).IsEqualTo(api.Image);
        await Assert.That(item.IsActive).IsTrue();
        await Assert.That(item.IsMinimized).IsFalse();
        api.Iconic = Minimized;
        api.Foreground = 0;
        api.IdentityResult = -1;
        item = system.ReadWindows(0)[0];
        await Assert.That(item.ApplicationId).IsEqualTo(api.Image);
        await Assert.That(item.IsActive).IsFalse();
        await Assert.That(item.IsMinimized).IsTrue();
        api.IdentityResult = 0;
        api.Identity = string.Empty;
        api.ImageResult = 0;
        item = system.ReadWindows(0)[0];
        await Assert.That(item.ApplicationId).IsEqualTo(string.Empty);
        api.Process = 0;
        await Assert.That(system.ReadWindows(0)[0].ExecutablePath).IsEqualTo(string.Empty);
        api.EnumerationResult = 0;
        await Assert.That(() => system.ReadWindows(0)).Throws<InvalidOperationException>();
        api.EnumerationResult = 1;
        api.ThrowOnCaption = true;
        await Assert.That(() => system.ReadWindows(0)).Throws<InvalidOperationException>();
    }

    /// <summary>Reuses immutable metadata while keeping independent snapshots.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReusesUnchangedText()
    {
        const string updated = "Updated";
        var api = new FakeNativeApi();
        var system = new NativeWindowSystem(api);
        var first = system.ReadWindows(0)[0];
        await Assert.That(api.OpenCount).IsEqualTo(1);
        var second = system.ReadWindows(0)[0];
        await Assert.That(ReferenceEquals(first.Title, second.Title)).IsTrue();
        await Assert.That(ReferenceEquals(first.ApplicationId, second.ApplicationId)).IsTrue();
        await Assert.That(ReferenceEquals(first.ExecutablePath, second.ExecutablePath)).IsTrue();
        api.Caption = updated;
        api.Image = "updated.exe";
        api.Identity = "updated.app";
        var third = system.ReadWindows(0)[0];
        await Assert.That(third.Title).IsEqualTo(updated);
        await Assert.That(third.ExecutablePath).IsEqualTo("updated.exe");
        await Assert.That(third.ApplicationId).IsEqualTo("updated.app");
        await Assert.That(first.Title).IsEqualTo("Editor");
        await Assert.That(system.ReadWindows(1).Count).IsEqualTo(0);
        await Assert.That(system.ReadWindows(0)[0].Title).IsEqualTo(updated);
    }

    /// <summary>Checks native action outcomes and exact odd work-area tiling.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RoutesNativeActions()
    {
        var api = new FakeNativeApi();
        var system = new NativeWindowSystem(api);
        await Assert.That(system.Foreground).IsEqualTo(api.Foreground);
        await Assert.That(system.GetProcessId(1)).IsEqualTo(api.ProcessId);
        await Assert.That(system.Activate(1)).IsTrue();
        api.Iconic = Minimized;
        api.ActivationResult = 0;
        await Assert.That(system.Activate(1)).IsFalse();
        await Assert.That(system.Minimize(1)).IsTrue();
        api.ShowResult = 0;
        await Assert.That(system.Minimize(1)).IsFalse();
        await Assert.That(system.Close(1)).IsTrue();
        api.CloseResult = 0;
        await Assert.That(system.Close(1)).IsFalse();
        await Assert.That(system.Snap(1, SnapPosition.Left)).IsTrue();
        await Assert.That(api.LastX).IsEqualTo(-RightWidth);
        await Assert.That(api.LastWidth).IsEqualTo(LeftWidth);
        await Assert.That(api.LastHeight).IsEqualTo(FullHeight);
        await Assert.That(system.Snap(1, SnapPosition.Right)).IsTrue();
        await Assert.That(api.LastX).IsEqualTo(-1);
        await Assert.That(api.LastWidth).IsEqualTo(RightWidth);
        await Assert.That(system.Snap(1, SnapPosition.Maximize)).IsTrue();
        await Assert.That(api.LastWidth).IsEqualTo(FullWidth);
        api.PositionResult = 0;
        await Assert.That(system.Snap(1, SnapPosition.Left)).IsFalse();
        api.MonitorResult = 0;
        await Assert.That(system.Snap(1, SnapPosition.Left)).IsFalse();
    }

    /// <summary>Calls failure paths with an unaligned invalid handle.</summary>
    /// <returns>The native failure codes.</returns>
    /// <exception cref="InvalidOperationException">The invalid handle unexpectedly resolves.</exception>
    private static int[] ProbeInvalidWindow()
    {
        if (SafeNativeMethods.IsWindow(InvalidWindow) != 0)
        {
            throw new InvalidOperationException("The negative test handle unexpectedly identifies a real window.");
        }

        var api = new NativeApi();
        return [api.ShowWindowAsync(InvalidWindow, 0), api.SetForegroundWindow(InvalidWindow), api.PostMessageW(InvalidWindow, 0, 0, 0), api.SetWindowPos(InvalidWindow, 0, 0, 0, 0, 0, 0)];
    }

    /// <summary>Reads monitor layout through the native forwarding boundary.</summary>
    /// <returns>The nearest monitor information.</returns>
    private static unsafe NativeMethods.MonitorInfo ReadMonitor()
    {
        const uint nearest = 2;
        var api = new NativeApi();
        var info = new NativeMethods.MonitorInfo { Size = (uint)sizeof(NativeMethods.MonitorInfo), Monitor = default, Flags = 0 };
        var monitor = api.MonitorFromWindow(0, nearest);
        _ = api.GetMonitorInfoW(monitor, ref info);
        return info;
    }

    /// <summary>Validates the failure target without changing desktop state.</summary>
    private static partial class SafeNativeMethods
    {
        /// <summary>Checks whether a handle identifies a live window.</summary>
        /// <param name="window">The candidate handle.</param>
        /// <returns>Nonzero only for an existing window.</returns>
        [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial int IsWindow(nint window);
    }
}
