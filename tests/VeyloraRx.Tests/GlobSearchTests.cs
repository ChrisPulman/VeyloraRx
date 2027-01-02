// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks filename wildcard queries across both file search surfaces.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Verifies literal extraction and repeated matches against packed paths.</summary>
    /// <param name="expression">Pattern and optional additional predicates.</param>
    /// <param name="literal">Required prefilter.</param>
    /// <param name="expected">Expected whole-name match.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments("*.PDF", ".PDF", true)]
    [Arguments("r*po??-*.pdf", ".pdf", true)]
    [Arguments("glob:*report*.* ext:pdf", "report", true)]
    [Arguments("glob:* name:annual", "annual", false)]
    [Arguments(@"glob:*\report*.pdf", @"\report", false)]
    [Arguments("glob:", "", false)]
    [Arguments("glob:**", "", true)]
    [Arguments("glob:report", "report", false)]
    [Arguments("glob:report-??.pdf", "report-", true)]
    [Arguments("glob:report-?.pdf", "report-", false)]
    public async Task GlobSearchPrefilter(string expression, string literal, bool expected)
    {
        const int Iterations = 1024;
        const string Candidate = @"C:\archive\report-24.pdf";
        var query = FileQuery.Parse(expression)!;
        await Assert.That(query.Name).IsEqualTo(literal);
        await Assert.That(query.MatchesPath(Candidate)).IsEqualTo(expected);
        var correct = true;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            correct &= query.MatchesPath(Candidate) == expected;
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(correct).IsTrue();
        await Assert.That(bytes).IsEqualTo(0L);
    }

    /// <summary>Checks whole-name wildcard matching using a folder snapshot and a drive index.</summary>
    /// <param name="query">The search expression.</param>
    /// <param name="expectedNames">Expected names separated by vertical bars.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("*.log", "alpha.log")]
    [Arguments("report??.txt content:needle", "report12.txt|report 2.TXT")]
    [Arguments("glob:report?.txt", "report1.txt")]
    [Arguments("glob:REPORT*.TXT", "report1.txt|report12.txt|report 2.TXT")]
    [Arguments("glob:\"report ?.txt\"", "report 2.TXT")]
    [Arguments("glob:*.txt ext:txt name:report", "report1.txt|report12.txt|report 2.TXT")]
    [Arguments("glob:*", "report1.txt|report12.txt|report 2.TXT|alpha.log|README")]
    [Arguments("glob:report.txt", "")]
    [Arguments("glob:??????", "README")]
    public async Task GlobSearchAcrossFolderAndDrive(string query, string expectedNames)
    {
        using var root = new SessionRoot();
        var token = CancellationToken.None;
        string[] names = ["report1.txt", "report12.txt", "report 2.TXT", "alpha.log", "README"];
        var paths = new string[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            paths[index] = Path.Join(root.Path, names[index]);
            await File.WriteAllTextAsync(paths[index], "needle", token);
        }

        var expected = new HashSet<string>(expectedNames.Split('|', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        var folder = FolderSnapshot.Read(root.Path, FolderOrder.Name, token);
        var catalog = new DriveCatalog(Path.Join(root.Path, DriveStateDirectory)) { Serial = static _ => 1, Files = (_, _) => paths };
        await catalog.RefreshAsync([root.Path], false, static () => { }, token);

        var view = new FolderView(folder, query, token);
        await Assert.That(view.Count).IsEqualTo(expected.Count);
        for (var index = 0; index < view.Count; index++)
        {
            await Assert.That(expected.Contains(Path.GetFileName(view.Row(index).Target))).IsTrue();
        }

        var indexed = catalog.Search(query, [], static () => false, token);
        await Assert.That(indexed.Count).IsEqualTo(expected.Count);
        foreach (var result in indexed)
        {
            await Assert.That(expected.Contains(Path.GetFileName(result.Target))).IsTrue();
        }
    }
}
