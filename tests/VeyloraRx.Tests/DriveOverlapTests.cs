// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Search;

namespace VeyloraRx.Tests;

/// <summary>Checks independent filename queries against the same drive snapshot.</summary>
public sealed partial class DesktopTests
{
    /// <summary>One stalled search must not stop another window or mix their results.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DriveSearchesOverlapWithoutSharingScratch()
    {
        const string AlphaName = "alpha.txt";
        const string BetaName = "beta.txt";
        const int ExpectedRows = 2;
        const int DeadlineSeconds = 10;
        var deadline = TimeSpan.FromSeconds(DeadlineSeconds);
        using var root = new SessionRoot();
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var alpha = Path.Combine(root.Path, AlphaName);
        var alphaOther = Path.Combine(root.Path, "alpha-other.txt");
        var beta = Path.Combine(root.Path, BetaName);
        var betaOther = Path.Combine(root.Path, "beta-other.txt");
        string[] paths = [alpha, alphaOther, beta, betaOther];
        var catalog = new DriveCatalog(root.Path) { Files = (_, _) => paths, Serial = static _ => 0 };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        SearchResult[] localAlpha = [new(AlphaName, alpha, SearchResultKind.File), new(AlphaName, alpha, SearchResultKind.File)];
        SearchResult[] localBeta = [new(BetaName, beta, SearchResultKind.File), new(BetaName, beta, SearchResultKind.File)];
        bool PauseAlpha()
        {
            _ = started.TrySetResult();
            release.Wait();
            return false;
        }

        var first = Task.Run(() => catalog.Search("alpha", localAlpha, PauseAlpha, CancellationToken.None));
        Task<IReadOnlyList<SearchResult>>? second = null;
        IReadOnlyList<SearchResult>? betaResults = null;
        try
        {
            await started.Task.WaitAsync(deadline);
            second = Task.Run(() => catalog.Search("beta", localBeta, static () => false, CancellationToken.None));
            betaResults = await second.WaitAsync(deadline);
        }
        finally
        {
            release.Set();
            await first.WaitAsync(deadline);
            if (second is not null)
            {
                await second.WaitAsync(deadline);
            }
        }

        var alphaResults = await first;
        await Assert.That(alphaResults.Count).IsEqualTo(ExpectedRows);
        await Assert.That(alphaResults[0].Target).IsEqualTo(alpha);
        await Assert.That(alphaResults[1].Target).IsEqualTo(alphaOther);
        await Assert.That(betaResults!.Count).IsEqualTo(ExpectedRows);
        await Assert.That(betaResults[0].Target).IsEqualTo(beta);
        await Assert.That(betaResults[1].Target).IsEqualTo(betaOther);
    }
}
