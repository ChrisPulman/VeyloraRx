// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Validates host parsing before any native operation.</summary>
public sealed class HostParsingTests
{
    /// <summary>RGB HTML colors are converted into Windows BGR values.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Colors()
    {
        await Assert.That(Palette.Color("#123456")).IsEqualTo(0x563412U);
        await Assert.That(Palette.Color("#FFFFFF")).IsEqualTo(0xFFFFFFU);
        await Assert.That(Palette.Color("#000000")).IsEqualTo(0U);
        await Assert.That(static () => Palette.Color("#invalid")).Throws<FormatException>();
    }

    /// <summary>Malformed guard invocations stop before observing another process.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task GuardRejectsMalformedArguments()
    {
        const string GuardFlag = "--guard";
        const string BadToken = "token";
        const int BadArguments = 2;
        string[][] cases =
        [
            [],
            [GuardFlag],
            ["other", "1", "2", "3", BadToken],
            [GuardFlag, "bad", "2", "3", BadToken],
            [GuardFlag, "1", "bad", "3", BadToken],
            [GuardFlag, "1", "2", "bad", BadToken],
            [GuardFlag, "1", "2", "-1", BadToken],
            [GuardFlag, "1", "2", "3", BadToken, "extra"],
        ];
        foreach (var args in cases)
        {
            await Assert.That(Program.Guard(args)).IsEqualTo(BadArguments);
        }

        await Assert.That(Program.Main([GuardFlag])).IsEqualTo(BadArguments);
    }
}
