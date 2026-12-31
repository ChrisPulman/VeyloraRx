// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises confirmation and key pairing on an isolated desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks selection changes, timeout, cancellation and a replaced owner never cause a close.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RejectsExpiredAndStaleActions()
    {
        var trace = await SessionTrace(CheckConfirmation);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|close:20");
    }

    /// <summary>Checks protected combinations, matching key releases and privacy reset.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RoutesOnlyAssignedKeys()
    {
        var trace = await SessionTrace(CheckKeyPairs);
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True|True");
    }

    /// <summary>Verifies the same subject remains selected before a close request.</summary>
    /// <returns>Observed confirmation states.</returns>
    private static List<string> CheckConfirmation()
    {
        using var fixture = new RoutingFixture();
        var host = fixture.Host;
        var model = fixture.Model;
        const int Delete = 46;
        const int Escape = 27;
        var owner = model.Windows[1];
        var row = new Tile(owner.Title, RoutingWindowVerb, "20") { Window = owner };
        fixture.Keys(row, Delete);
        var prompt = row with { ConfirmRemoval = true };
        var trace = new List<string> { TileText.Hint(prompt).Contains("Esc", StringComparison.Ordinal).ToString() };
        host.ExpireConfirmation(0);
        host.AcceptSelection(long.MaxValue);
        trace.Add((fixture.Windows.Calls.Count == 0).ToString());
        fixture.Keys(row, Delete);
        host.ExpireConfirmation(long.MaxValue);
        trace.Add((fixture.Windows.Calls.Count == 0).ToString());
        fixture.Keys(row, Delete);
        _ = host.RouteKey(new() { Window = GetFocus(), Message = 0x100, Word = Escape }, out _);
        trace.Add(model.State.IsOpen.ToString());
        foreach (var changed in new[] { row with { Verb = "other" }, row with { Target = "10" }, row with { Window = null } })
        {
            fixture.Keys(row, Delete);
            model.Rows[0] = changed;
            host.AcceptSelection(0);
        }

        fixture.Keys(row, Delete);
        model.Rows.Add(new("other", RoutingLaunchVerb, "local"));
        model.State.Select(1);
        fixture.Keys(row, Delete);
        model.Windows = [owner with { ProcessId = 0xFF }];
        host.AcceptSelection(0);
        trace.Add((fixture.Windows.Calls.Count == 0).ToString());
        model.Windows = [owner];
        fixture.Keys(row, Delete);
        host.AcceptSelection(0);
        trace.Add(string.Join(',', fixture.Windows.Calls));
        return trace;
    }

    /// <summary>Routes native messages and modifiers without synthesizing global keyboard input.</summary>
    /// <returns>Pass-through, delivery and release observations.</returns>
    private static List<string> CheckKeyPairs()
    {
        const int Delete = 46;
        const int Return = 13;
        const int Escape = 27;
        const uint SessionChange = 0x02B1;
        const int Lock = 7;
        using var fixture = new RoutingFixture();
        var host = fixture.Host;
        _ = Call(host, "apps");
        var down = new NativeMessage { Window = GetFocus(), Message = 0x100, Word = 0x28 };
        var up = down with { Message = 0x101 };
        var trace = new List<string>();
        var protectedKeys = true;
        foreach (var modifier in new[] { 0x5B, 0x5C, 0x12, 0x10, 0x11 })
        {
            fixture.Modifier = modifier;
            foreach (var key in new[] { Delete, Return, Escape })
            {
                var routed = host.RouteKey(down with { Word = (nuint)key }, out var bypass);
                protectedKeys &= !routed && bypass;
            }
        }

        trace.Add(protectedKeys.ToString());
        fixture.Modifier = 0;
        trace.Add((!host.RouteKey(down with { Word = 0xFF }, out _)).ToString());
        trace.Add((!host.RouteKey(down with { Window = fixture.Bar }, out _)).ToString());
        trace.Add(host.RouteKey(down, out _).ToString());
        trace.Add(host.RouteKey(up, out _).ToString());
        trace.Add((!host.RouteKey(up, out _)).ToString());
        _ = host.RouteKey(down, out _);
        _ = SendMessage(fixture.Bar, SessionChange, Lock, 0);
        trace.Add((!host.RouteKey(up, out _)).ToString());
        trace.Add((!host.RouteKey(down, out _)).ToString());
        return trace;
    }
}
