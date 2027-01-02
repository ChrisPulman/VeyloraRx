// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Tests the live window card against an isolated shell and observed session.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Only a verified, current window reaches the thumbnail presenter.</summary>
    /// <returns>Asynchronous checks.</returns>
    [Test]
    public async Task WindowCardLifetime()
    {
        var trace = await SessionTrace(ExercisePreview);
        await Assert.That(trace).IsEqualTo("1|True|True|True|True|True|True|True");
    }

    /// <summary>Exercises current-desktop checks after shutdown or without a source.</summary>
    /// <returns>Asynchronous checks.</returns>
    [Test]
    public async Task RequiresKnownDesktop()
    {
        var desktops = new VirtualDesktops(new RoutingDesktops(), Environment.CurrentManagedThreadId);
        var missing = desktops.IsKnownCurrent(0);
        var valid = desktops.IsKnownCurrent(1);
        desktops.Dispose();
        var disposed = desktops.IsKnownCurrent(1);
        await Assert.That(missing).IsFalse();
        await Assert.That(valid).IsTrue();
        await Assert.That(disposed).IsFalse();
    }

    /// <summary>Rechecks source identity and desktop before showing a completed result.</summary>
    /// <param name="replace">Whether a new lifetime reuses the selected handle.</param>
    /// <returns>Asynchronous checks.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WindowCardRejectsStalePreview(bool replace)
    {
        var trace = await SessionTrace(() =>
        {
            const int TimeoutSeconds = 5;
            using var root = new SessionRoot();
            using var recovery = new RecoverySession(new NoTakeover());
            using var model = new ShellModel(root.Path, root.Path);
            var provider = new RoutingDesktops();
            var hidden = false;
            using var host = new Desktop(model, recovery, new WindowCatalog(new RoutingWindows()), new VirtualDesktops(provider, Environment.CurrentManagedThreadId))
            {
                ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
                SetFrameAttribute = static (nint _, uint _, in uint _, uint _) => 0,
                ShowThumbnail = (_, window, bounds) =>
                {
                    Volatile.Write(ref hidden, window == 0);
                    return bounds;
                },
            };
            host.Prepare(true);
            var item = new WindowItem(1, 1, "Original", string.Empty, string.Empty, false, false) { ProcessStartTime = 1, ThreadId = 1 };
            model.Windows = [item];
            model.State.Open(ShellPage.Windows);
            if (replace)
            {
                model.Rows[0] = model.Rows[0] with { Window = item with { Title = "Replacement" } };
            }
            else
            {
                provider.Accepted = false;
            }

            var retired = SpinWait.SpinUntil(
                () =>
                {
                    host.Drain();
                    return Volatile.Read(ref hidden);
                },
                TimeSpan.FromSeconds(TimeoutSeconds));
            return [retired.ToString(), (host.VisiblePreview == 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Preserves the panel when an extra window cannot be created.</summary>
    /// <returns>Asynchronous checks.</returns>
    [Test]
    public async Task WindowCardMissingPreviewSurface()
    {
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var recovery = new RecoverySession(new NoTakeover());
            using var model = new ShellModel(root.Path, root.Path);
            var attempts = 0;
            using var host = new Desktop(model, recovery, new WindowCatalog(new RoutingWindows()), new VirtualDesktops(new RoutingDesktops(), Environment.CurrentManagedThreadId))
            {
                ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
                SetFrameAttribute = static (nint _, uint _, in uint _, uint _) => 0,
                ShowThumbnail = static (_, _, _) => default,
                CreatePreview = _ =>
                {
                    attempts++;
                    return 0;
                },
            };
            host.Prepare(true);
            model.Windows = [new WindowItem(1, 1, "Test", string.Empty, string.Empty, false, false) { ProcessStartTime = 1, ThreadId = 1 }];
            model.State.Open(ShellPage.Windows);
            return [(attempts == 1).ToString(), model.State.IsOpen.ToString(), (host.VisiblePreview == 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>A simulated stalled presenter cannot hold up the UI thread during recovery.</summary>
    /// <returns>Asynchronous checks.</returns>
    [Test]
    public async Task WindowCardRevealWhileBlocked()
    {
        var trace = await SessionTrace(static () =>
        {
            const int TimeoutSeconds = 5;
            using var root = new SessionRoot();
            using var recovery = new RecoverySession(new NoTakeover());
            using var model = new ShellModel(root.Path, root.Path);
            using var entered = new ManualResetEventSlim();
            using var proceed = new ManualResetEventSlim();
            var withdrawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
            var timedOut = false;
            using var host = new Desktop(model, recovery, new WindowCatalog(new RoutingWindows()), new VirtualDesktops(new RoutingDesktops(), Environment.CurrentManagedThreadId))
            {
                ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
                SetFrameAttribute = static (nint _, uint _, in uint _, uint _) => 0,
                ShowThumbnail = (_, window, bounds) =>
                {
                    if (window == 0)
                    {
                        withdrawn.SetResult();
                        return default;
                    }

                    entered.Set();
                    timedOut = !proceed.Wait(timeout);
                    return bounds;
                },
            };
            host.Prepare(true);
            model.Windows = [new WindowItem(1, 1, "Blocked", string.Empty, string.Empty, false, false) { ProcessStartTime = 1, ThreadId = 1 }];
            model.State.Open(ShellPage.Windows);
            var started = entered.Wait(timeout);
            try
            {
                _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
            }
            finally
            {
                proceed.Set();
            }

            var hidden = SpinWait.SpinUntil(() => withdrawn.Task.IsCompleted, timeout);
            host.Drain();
            return [started.ToString(), hidden.ToString(), timedOut.ToString(), model.State.IsOpen.ToString(), (host.VisiblePreview == 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|False|False|True");
    }

    /// <summary>Drains only the private shell inbox until the synthetic result is visible.</summary>
    /// <param name="host">Private host.</param>
    /// <exception cref="TimeoutException">No preview was delivered.</exception>
    private static void AwaitPreview(Desktop host)
    {
        const int TimeoutSeconds = 5;
        if (!SpinWait.SpinUntil(
            () =>
            {
                host.Drain();
                return host.VisiblePreview != 0;
            },
            TimeSpan.FromSeconds(TimeoutSeconds)))
        {
            throw new TimeoutException("No preview was delivered.");
        }
    }

    /// <summary>Checks identity, position and privacy transitions without presenting other desktop content.</summary>
    /// <returns>The ordered observations.</returns>
    private static List<string> ExercisePreview()
    {
        const int Second = 2;
        const int MissingTime = 3;
        const int MissingWindow = 4;
        const int SessionLock = 7;
        const int SessionChange = 0x2B1;
        using var root = new SessionRoot();
        using var recovery = new RecoverySession(new NoTakeover());
        using var model = new ShellModel(root.Path, root.Path);
        var provider = new RoutingDesktops();
        var calls = 0;
        var card = false;
        var owner = Environment.CurrentManagedThreadId;
        using var host = new Desktop(model, recovery, new WindowCatalog(new RoutingWindows()), new VirtualDesktops(provider, Environment.CurrentManagedThreadId))
        {
            ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
            SetFrameAttribute = static (nint _, uint _, in uint _, uint _) => 0,
            ShowThumbnail = (panel, window, bounds) =>
            {
                if (window == 0)
                {
                    return default;
                }

                calls++;
                card = owner != Environment.CurrentManagedThreadId && panel != 0 && window == 1 && bounds.Left > 0 && bounds.Top > 0 && bounds.Right > bounds.Left && bounds.Bottom > bounds.Top;
                return bounds;
            },
        };
        host.Prepare(true);
        var item = new WindowItem(1, 1, "Test", string.Empty, string.Empty, false, false) { ProcessStartTime = 1, ThreadId = 1 };
        model.Windows = [item, item with { ThreadId = 0 }, item with { ProcessId = Second }, item with { ProcessStartTime = 0 }];
        model.State.Open(ShellPage.Windows);
        AwaitPreview(host);
        var trace = new List<string> { calls.ToString(), card.ToString() };
        model.State.Select(1);
        model.State.Select(Second);
        model.State.Select(MissingTime);
        model.Rows.Add(new("Invalid", "window", "1"));
        model.State.Select(MissingWindow);
        trace.Add((calls == 1).ToString());
        provider.Accepted = false;
        model.State.Select(0);
        trace.Add((calls == 1).ToString());
        provider.Accepted = true;
        model.State.Select(1);
        model.State.Select(0);
        AwaitPreview(host);
        trace.Add((calls == Second).ToString());
        _ = SendMessage(host.Bar, SessionChange, SessionLock, 0);
        trace.Add((!model.State.IsOpen && host.VisiblePreview == 0).ToString());
        trace.Add((!model.History.IsSessionAvailable).ToString());
        model.State.Open(ShellPage.Windows);
        trace.Add((calls == Second).ToString());
        return trace;
    }
}
