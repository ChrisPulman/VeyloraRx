// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Checks native placement only on a disposable window in a never-activated desktop.</summary>
public sealed class LayoutNativeApiTests
{
    /// <summary>Defines desktop object rights without switching the input desktop.</summary>
    private const uint DesktopRights = 0x01FF;

    /// <summary>Defines a conventional invisible top-level test window.</summary>
    private const uint WindowStyle = 0x00CF0000;

    /// <summary>Defines tool-window screen-coordinate placement.</summary>
    private const uint ToolWindow = 0x80;

    /// <summary>Defines the test window margin.</summary>
    private const int Margin = 20;

    /// <summary>Defines the test window width.</summary>
    private const int Width = 200;

    /// <summary>Defines the test window height.</summary>
    private const int Height = 100;

    /// <summary>Defines native placement size.</summary>
    private const uint PlacementSize = 44;

    /// <summary>Defines nonactivating visibility on the private desktop.</summary>
    private const uint ShowWithoutActivation = 4;

    /// <summary>Checks native forwarding and cleanup away from all user windows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PlacesOnlyPrivateDesktopWindow()
    {
        var completion = new TaskCompletionSource<List<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(ProbePrivateDesktop());
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        });
        thread.Start();
        foreach (var result in await completion.Task)
        {
            await Assert.That(result).IsTrue();
        }
    }

    /// <summary>Owns a temporary desktop and its test window for one synchronous probe.</summary>
    /// <returns>The native placement and cleanup results.</returns>
    /// <exception cref="InvalidOperationException">The isolated desktop or test window cannot be created.</exception>
    private static List<bool> ProbePrivateDesktop()
    {
        var original = SafeNativeMethods.GetThreadDesktop(SafeNativeMethods.GetCurrentThreadId());
        var desktop = SafeNativeMethods.CreateDesktopW($"VeyloraRxLayoutTest{Guid.NewGuid():N}", 0, 0, 0, DesktopRights, 0);
        if (desktop == 0)
        {
            throw new InvalidOperationException("Cannot create the isolated layout test desktop.");
        }

        nint window = 0;
        var attached = false;
        var results = new List<bool>();
        try
        {
            if (SafeNativeMethods.SetThreadDesktop(desktop) == 0)
            {
                throw new InvalidOperationException("Cannot attach the isolated layout test thread.");
            }

            attached = true;
            window = SafeNativeMethods.CreateWindowExW(ToolWindow, "STATIC", "VeyloraRx isolated placement test", WindowStyle, Margin, Margin, Width, Height, 0, 0, 0, 0);
            if (window == 0)
            {
                throw new InvalidOperationException("Cannot create the private layout test window.");
            }

            ProbeWindow(window, results);
        }
        finally
        {
            if (window != 0)
            {
                results.Add(SafeNativeMethods.DestroyWindow(window) != 0);
            }

            if (attached)
            {
                results.Add(SafeNativeMethods.SetThreadDesktop(original) != 0);
            }

            results.Add(SafeNativeMethods.CloseDesktop(desktop) != 0);
        }

        return results;
    }

    /// <summary>Exercises placement calls only for the private owned window.</summary>
    /// <param name="window">The isolated test window.</param>
    /// <param name="results">The captured contract checks.</param>
    private static void ProbeWindow(nint window, List<bool> results)
    {
        var api = new LayoutNativeApi();
        var foreground = api.Foreground();
        results.Add(foreground == 0 || api.IsWindow(foreground));
        results.Add(api.IsWindow(window));
        results.Add(!api.IsWindow(0));
        results.Add(!api.IsMinimized(window));
        results.Add(api.UsesScreenCoordinates(window));
        results.Add(api.GetProcessId(window) == (uint)Environment.ProcessId);
        var monitor = api.Monitor(window);
        results.Add(monitor != 0);
        results.Add(api.ReadMonitor(monitor, out var info));
        results.Add(api.ReadPlacement(window, out var original));
        results.Add(original.Length == PlacementSize);
        var desired = original;
        desired.ShowCommand = ShowWithoutActivation;
        desired.NormalPosition = new() { Left = info.Work.Left + Margin, Top = info.Work.Top + Margin, Right = info.Work.Left + Margin + Width, Bottom = info.Work.Top + Margin + Height };
        results.Add(api.SetPlacement(window, desired));
        results.Add(api.ReadPlacement(window, out var placed));
        results.Add(placed.NormalPosition == desired.NormalPosition);
        results.Add(api.SetPlacement(window, original));
    }
}
