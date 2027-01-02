// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks composition of attribute filters with the search expression.</summary>
public sealed class AttributeFilterTests
{
    /// <summary>Uses the parser's token boundaries and case-insensitive operator and value rules.</summary>
    /// <param name="query">Expression to inspect.</param>
    /// <param name="term">Requested condition.</param>
    /// <param name="expected">Whether the condition is active.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", "", true)]
    [Arguments(" ", "", false)]
    [Arguments("", "attr:archive", false)]
    [Arguments("ATTR:ARCHIVE", "attr:archive", true)]
    [Arguments("name:\"my attr:archive\" attr:\"archive\"", "attr:archive", true)]
    [Arguments("name:\"my attr:archive\"", "attr:archive", false)]
    [Arguments("attr:\"archive", "attr:archive", true)]
    [Arguments("attr:archived", "attr:archive", false)]
    [Arguments("xattr:archive", "attr:archive", false)]
    [Arguments("attr:archive:extra", "attr:archive", false)]
    [Arguments("attr:archive", "archive", false)]
    [Arguments("plain", "attr:archive", false)]
    [Arguments("\tname:a\tattr:readonly ", "attr:archive", false)]
    [Arguments("name:a attr:archive", "attr:archive", true)]
    public async Task ContainsMatchesCompleteParsedConditions(string query, string term, bool expected) =>
        await Assert.That(AttributeFilter.Contains(query, term)).IsEqualTo(expected);

    /// <summary>Checks the scratch buffer limit before scanning an oversized input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FilterRejectsOversizedQuery() =>
        await Assert.That(static () => AttributeFilter.Toggle(new('x', Desktop.InputLength + 1), "attr:archive")).Throws<ArgumentOutOfRangeException>();

    /// <summary>Preserves unrelated terms when toggling a condition.</summary>
    /// <param name="query">Initial expression.</param>
    /// <param name="term">Condition to toggle.</param>
    /// <param name="expected">Edited expression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("name:\"unfinished", "attr:archive", "attr:archive name:\"unfinished")]
    [Arguments("", "attr:archive", "attr:archive")]
    [Arguments("name:report", "attr:archive", "name:report attr:archive")]
    [Arguments("name:report  ", "attr:archive", "name:report  attr:archive")]
    [Arguments("attr:archive", "attr:archive", "")]
    [Arguments("attr:archive attr:archive name:test", "attr:archive", "name:test")]
    [Arguments("name:a attr:archive size:42 attr:archive", "attr:archive", "name:a size:42")]
    [Arguments("name:a attr:archive attr:archive size:42", "attr:archive", "name:a size:42")]
    [Arguments("ATTR:ARCHIVE name:\"my file\" attr:\"archive\" size:42", "attr:archive", "name:\"my file\" size:42")]
    [Arguments("name:\"attr:archive\" attr:readonly", "attr:archive", "name:\"attr:archive\" attr:readonly attr:archive")]
    [Arguments("attr:archive\tattr:archive", "attr:archive", "")]
    [Arguments("attr:archived", "attr:archive", "attr:archived attr:archive")]
    public async Task ToggleKeepsUnrelatedExpression(string query, string term, string expected) =>
        await Assert.That(AttributeFilter.Toggle(query, term)).IsEqualTo(expected);
}
