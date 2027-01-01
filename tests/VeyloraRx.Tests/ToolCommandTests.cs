// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Recovery;

namespace VeyloraRx.Tests;

/// <summary>Exercises native tool handoffs without launching Windows tools.</summary>
public sealed partial class DesktopTests
{
    /// <summary>The native administration command.</summary>
    private const string ToolCommand = "tool";

    /// <summary>The registered device console.</summary>
    private const string DeviceManagerTool = "device-manager";

    /// <summary>Forwards the registered identifier unchanged and rejects switch text locally.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ToolClient()
    {
        const int InvalidUsage = 2;
        const string Name = "event-viewer";
        await using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        var result = await VeyloraRxCtl.Program.ExecuteAsync(
            [ToolCommand, Name, "--json"],
            output,
            static (request, _) => new(new Ipc.IpcResponse(request.RequestId, WorkerHandoff, Result: $"{request.Command} {request.Arguments[0]}")));
        await Assert.That(result).IsEqualTo(0);
        await Assert.That(output.ToString()).Contains("tool event-viewer");
        await Assert.That(await VeyloraRxCtl.Program.ExecuteAsync([ToolCommand, Name, "/switch"], output, static (_, _) => throw new InvalidOperationException())).IsEqualTo(InvalidUsage);
    }

    /// <summary>Accepts exactly the registered native tools across the control catalogue.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ToolHandoffs()
    {
        string[] expected =
        [
            DeviceManagerTool, "services", "event-viewer", "disk-management", "computer-management",
            "user-certificates", "computer-certificates", "task-scheduler", "system-information",
            "resource-monitor", "directx-diagnostics",
        ];
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var opened = new List<string>();
        using var host = new Desktop(model, recovery) { ExecuteControl = opened.Add };
        foreach (var item in Controls.SystemControls.Items)
        {
            var response = host.ProcessRequest(new(1, ToolCommand, ToolCommand, [item.Id]));
            if (expected.Contains(item.Id, StringComparer.Ordinal))
            {
                await Assert.That(item.Target.StartsWith("native:", StringComparison.Ordinal)).IsTrue();
                await Assert.That(response.Status).IsEqualTo(WorkerHandoff);
                await Assert.That(response.Result).IsEqualTo(item.Id);
                await Assert.That(opened[^1]).IsEqualTo(item.Id);
            }
            else
            {
                await Assert.That(response.Error!.Code).IsEqualTo(WorkerUnsupported);
            }
        }

        await Assert.That(opened.Count).IsEqualTo(expected.Length);
        foreach (var id in expected)
        {
            await Assert.That(opened).Contains(id);
        }
    }

    /// <summary>Rejects unknown, malformed and extra arguments without handing off.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ToolRejectsInvalidRequests()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var opened = new List<string>();
        using var host = new Desktop(model, recovery) { ExecuteControl = opened.Add };
        const int TooLong = 33;
        string[][] arguments =
        [
            [], [string.Empty], ["unknown-tool"], ["Device-Manager"], ["device-manager "],
            ["native:devmgmt.msc"], ["devmgmt.msc"], [DeviceManagerTool, "extra"],
            ["device-manager /switch"], [new string('a', TooLong)],
        ];
        foreach (var args in arguments)
        {
            var response = host.ProcessRequest(new(1, "rejected-tool", ToolCommand, args));
            await Assert.That(response.Status).IsEqualTo("error");
            await Assert.That(response.Error!.Code).IsEqualTo(WorkerUnsupported);
        }

        await Assert.That(opened.Count).IsEqualTo(0);
    }

    /// <summary>Reports launcher refusal without exposing private diagnostics.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ToolLauncherRefusal()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var host = new Desktop(model, recovery) { ExecuteControl = static _ => throw new System.ComponentModel.Win32Exception("private diagnostic") };
        var response = host.ProcessRequest(new(1, "denied-tool", ToolCommand, [DeviceManagerTool]));
        await Assert.That(response.Status).IsEqualTo("error");
        await Assert.That(response.Error!.Code).IsEqualTo("failed");
        await Assert.That(response.Error.Message).IsEqualTo("VeyloraRx could not complete the request.");
    }
}
