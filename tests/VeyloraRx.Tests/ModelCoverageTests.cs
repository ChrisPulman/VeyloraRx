// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Settings;

namespace VeyloraRx.Tests;

/// <summary>Exercises remaining model recovery and preference paths using isolated storage.</summary>
public sealed class ModelCoverageTests
{
    /// <summary>Recovers damaged local plans and retains enabled history on explicit reload.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RecoveryAndReload()
    {
        var root = Path.Combine(Path.GetTempPath(), $"VeyloraRx-model-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "plans.json"), "{");
            using var model = new ShellModel(root, root);
            await Assert.That(model.Plans.RecoveryFilePath).IsNotNull();
            await Assert.That(model.Alerts.Count).IsEqualTo(1);
            model.State.Open(ShellPage.Notifications);
            model.Project();
            await Assert.That(model.Rows[1].Title).IsEqualTo("VeyloraRx preserved your unreadable plans file in its data directory.");
            model.Save(model.Settings with { ClipboardHistory = true });
            model.History.SetSessionMonitoring(true);
            _ = model.History.Add("Temporary model history");
            model.Reload();
            await Assert.That(model.History.Items.Count).IsEqualTo(1);
            model.State.Open(ShellPage.Clipboard);
            model.Project();
            await Assert.That(model.Rows[0].Target).IsEqualTo("Temporary model history");
            var store = new SettingsStore(Path.Combine(root, "settings.json"));
            store.Save(model.Settings with { ClipboardHistory = false }, true);
            model.Reload();
            await Assert.That(model.History.Items.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
