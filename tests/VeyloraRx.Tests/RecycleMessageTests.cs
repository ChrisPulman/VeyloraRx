// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks lazy, shared Recycle Bin notifications on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Only decoded changes invalidate cached totals without rediscovering locations.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task RecycleNotificationRefreshesDriveDetails()
    {
        var trace = await SessionTrace(CheckRecycleMessages);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Uses a synthetic notification decoder without changing the user's bin.</summary>
    /// <returns>Registration, cache and folder generation observations.</returns>
    private static List<string> CheckRecycleMessages()
    {
        const int Sender = 2;
        const string Pending = "Reading drive details…";
        using var fixture = new FilesFixture();
        var host = fixture.Host;
        _ = SendMessage(host.Bar, Desktop.RecycleMessage, 0, 0);
        List<string> trace = [(host.ReadRecycleChange is null).ToString()];
        fixture.Open();
        trace.Add((host.ReadRecycleChange is not null).ToString());
        var revision = fixture.Revision;
        host.ReadRecycleChange = static (word, data) => word == 1 && data == Sender;
        bool Ready() => host.ResultAt(0).Metadata != Pending;
        trace.Add(WaitForPackages(host, Ready).ToString());
        _ = SendMessage(host.Bar, Desktop.RecycleMessage, 0, 0);
        trace.Add(Ready().ToString());
        _ = SendMessage(host.Bar, Desktop.RecycleMessage, 1, Sender);
        trace.Add((!Ready()).ToString());
        trace.Add(WaitForPackages(host, Ready).ToString());
        trace.Add((fixture.Revision == revision).ToString());
        return trace;
    }
}
