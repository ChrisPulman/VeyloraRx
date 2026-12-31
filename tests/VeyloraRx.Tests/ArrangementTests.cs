// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;

namespace VeyloraRx.Tests;

/// <summary>Verifies the layout page using a recording placement platform.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Drives one-step undo and all three layout strategies from real launcher controls.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ArrangeOnlyLauncherMonitor()
    {
        var trace = await SessionTrace(ArrangeSelectedDisplay);
        await Assert.That(trace).IsEqualTo("Notifications|True|True|True|True|True|True|3|3|True|True");
    }

    /// <summary>Captures window commands and never changes a desktop outside this test.</summary>
    /// <returns>Ordered navigation and placement observations.</returns>
    private static List<string> ArrangeSelectedDisplay()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var undo = new Tile("Undo", ShellModel.ArrangeVerb, "Undo");
        var trace = new List<string>();
        using (var isolated = new Desktop(model, recovery))
        {
            isolated.Prepare(true);
            isolated.ForgetPlacement(1);
            InvokeIsolatedRow(isolated, model, undo);
            trace.Add(model.State.Page.ToString());
        }

        using var windows = new PlacementProbe();
        using var layouts = new WindowLayouts(windows, Environment.CurrentManagedThreadId);
        using var host = new Desktop(model, recovery, arrangements: layouts);
        host.Prepare(true);
        foreach (var kind in Enum.GetValues<WindowLayoutKind>())
        {
            model.State.Open(ShellPage.Layouts);
            var row = model.Rows.Find(item => item.Target == kind.ToString());
            InvokeIsolatedRow(host, model, row);
            trace.Add((!model.State.IsOpen).ToString());
            InvokeIsolatedRow(host, model, undo);
            trace.Add((!model.State.IsOpen).ToString());
        }

        trace.Add(windows.Applied.ToString(CultureInfo.InvariantCulture));
        trace.Add(windows.Restored.ToString(CultureInfo.InvariantCulture));
        trace.Add((windows.Owner == host.Panel).ToString());
        _ = layouts.Arrange(WindowLayoutKind.Grid);
        host.ForgetPlacement(1);
        trace.Add((layouts.Undo() == 0).ToString());
        return trace;
    }

    /// <summary>Retains the activation anchor and counts operations on a synthetic workspace.</summary>
    private sealed class PlacementProbe : IWindowLayoutPlatform
    {
        /// <summary>Gets the last launcher anchor.</summary>
        internal nint Owner { get; private set; }

        /// <summary>Gets the number of moves.</summary>
        internal int Applied { get; private set; }

        /// <summary>Gets the latest placement.</summary>
        internal LayoutRectangle Area { get; private set; }

        /// <summary>Gets the number of undos.</summary>
        internal int Restored { get; private set; }

        /// <inheritdoc/>
        public LayoutWorkspace Capture(nint anchor)
        {
            const int Width = 800;
            const int Height = 600;
            Owner = anchor;
            var userWindow = new WindowItem(1, 1, "Fixture", string.Empty, string.Empty, false, true);
            return new(1, new(0, 0, Width, Height), 0, 0, [new(userWindow, default, false)]);
        }

        /// <inheritdoc/>
        public LayoutWorkspace Capture(WindowItem item)
        {
            const int Width = 1200;
            const int Height = 800;
            return new(1, new(-Width, 0, 0, Height), 0, 0, [new(item, default, false)]);
        }

        /// <inheritdoc/>
        public bool Apply(in LayoutTarget target, in LayoutRectangle rectangle, LayoutWorkspace workspace)
        {
            Area = rectangle;
            Applied++;
            return true;
        }

        /// <inheritdoc/>
        public bool Restore(in LayoutTarget target)
        {
            Restored++;
            return true;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
