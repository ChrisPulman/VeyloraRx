// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using VeyloraRx.Recovery;

namespace VeyloraRx;

/// <summary>Starts the desktop, recovery guard or standalone repair path.</summary>
internal static class Program
{
    /// <summary>Selects the requested session or recovery mode.</summary>
    /// <param name="args">The args.</param>
    /// <returns>The resulting main value.</returns>
    [STAThread]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Main(string[] args) => Start(args, new());

    /// <summary>Starts one instance or sends an asynchronous request to an existing session.</summary>
    /// <param name="args">Process arguments.</param>
    /// <param name="options">Desktop resources.</param>
    /// <returns>The process exit code.</returns>
    internal static int Start(string[] args, SessionOptions options)
    {
        if (args is ["--guard", ..])
        {
            return Guard(args);
        }

        // Publish the latch before claiming the instance. The window and guard do not exist yet.
        using var reveal = new EventWaitHandle(false, EventResetMode.ManualReset, $"{options.InstanceName}.Reveal");
        using var platform = options.OpenRecovery();
        if (args is ["--restore"])
        {
            _ = reveal.Set();
            Notify(Desktop.RevealMessage);
            return platform.RestoreExplorer() ? 0 : 1;
        }

        var safe = args.Contains("--safe", StringComparer.OrdinalIgnoreCase);
        using var instance = new Mutex(false, options.InstanceName, out var first);
        if (!first)
        {
            if (safe)
            {
                _ = reveal.Set();
            }

            Notify(safe ? Desktop.RevealMessage : Desktop.OpenSettings);
            return !safe || platform.RestoreExplorer() ? 0 : 1;
        }

        // Resolve an abandoned takeover before opening any optional user data.
        var restored = platform.RestoreExplorer();
        using var recovery = new RecoverySession(platform);
        using var model = new ShellModel(options.Roaming, options.Local);
        if (!restored)
        {
            safe = true;
            model.AddAlert("Windows recovery was incomplete. Takeover is disabled for this session. Try VeyloraRx.exe --restore.");
        }

        using var desktop = new Desktop(model, recovery, layout: options.Layout)
        {
            IndexOptions = options.Index,
            CommandEndpoint = options.Endpoint,
            RevealRequest = reveal,
            Drives = new(Path.Combine(options.Local, "Search")),
        };
        return desktop.Run(safe);
    }

    /// <summary>Validates guard arguments before opening process handles.</summary>
    /// <param name="args">The args.</param>
    /// <returns>The resulting guard value.</returns>
    internal static int Guard(string[] args)
    {
        const int BadArguments = 2;
        return args is ["--guard", var process, var handle, var message, var token]
            && int.TryParse(process, CultureInfo.InvariantCulture, out var pid)
            && long.TryParse(handle, CultureInfo.InvariantCulture, out var window)
            && uint.TryParse(message, CultureInfo.InvariantCulture, out var notification)
            ? RecoveryGuard.Run(pid, (nint)window, notification, token)
            : BadArguments;
    }

    /// <summary>Requests a transition only if a session window is present.</summary>
    /// <param name="message">The application message.</param>
    private static void Notify(uint message)
    {
        var target = NativeMethods.FindWindow("Static", "VeyloraRx Desktop");
        if (target == 0)
        {
            return;
        }

        _ = NativeMethods.SendNotifyMessage(target, message, 0, 0);
    }
}
