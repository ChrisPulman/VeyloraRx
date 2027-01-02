// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;

namespace VeyloraRx.Tests;

/// <summary>Verifies navigation from the shared guide on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Reading keys leaves the selection alone. Enter opens a browser without executing the tab command.</summary>
    /// <returns>Live command and activation checks.</returns>
    [Test]
    public async Task NavigateShortcutGuide()
    {
        var trace = await SessionTrace(static () =>
        {
            const int Return = 13;
            using var fixture = new FilesFixture();
            var host = fixture.Host;
            _ = Call(host, "search", "? duplicate tab");
            var row = fixture.Model.Rows[0];
            var description = Call(host, "keys", "duplicate", "tab");
            var untouched = fixture.Model.State.Page == ShellPage.Search && fixture.Model.Rows.Count == 1 && fixture.Model.Rows[0] == row && host.Explorers.Count == 0;
            var handled = SnapKeyPress(host, Return);
            var opened = host.Explorers.Count == 1 && !fixture.Model.State.IsOpen;
            return [(description == row.Title).ToString(), untouched.ToString(), handled.ToString(), opened.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }
}
