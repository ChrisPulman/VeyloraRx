// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies cloud metadata without accessing a real cloud provider.</summary>
public sealed class DriveCloudTests
{
    /// <summary>Nonexistent metadata-only synthetic path.</summary>
    private const string SyntheticPath = "synthetic";

    /// <summary>Number of Windows Cloud reparse tag variants.</summary>
    private const int CloudTagCount = 16;

    /// <summary>Uses attributes alone for ordinary paths and rejects unavailable paths before probing tags.</summary>
    /// <param name="attributes">Synthetic file metadata.</param>
    /// <param name="expected">Expected local eligibility.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(FileAttributes.Normal, true)]
    [Arguments(FileAttributes.Directory, true)]
    [Arguments(FileAttributes.Hidden, false)]
    [Arguments(FileAttributes.System, false)]
    [Arguments(FileAttributes.Offline, false)]
    [Arguments((FileAttributes)0x40000, false)]
    [Arguments((FileAttributes)0x400000, false)]
    [Arguments(FileAttributes.ReparsePoint | FileAttributes.Offline, false)]
    public async Task AttributesAvoidNativeWork(FileAttributes attributes, bool expected) =>
        await Assert.That(DriveScan.Eligible(SyntheticPath, attributes, static _ => throw new InvalidOperationException())).IsEqualTo(expected);

    /// <summary>Allows hydrated cloud files and directories while rejecting partial, invalid, or non-cloud states.</summary>
    /// <param name="state">Synthetic Cloud Files API result.</param>
    /// <param name="expected">Expected local eligibility.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0U, false)]
    [Arguments(1U, true)]
    [Arguments(3U, true)]
    [Arguments(9U, true)]
    [Arguments(0x11U, false)]
    [Arguments(0x21U, false)]
    [Arguments(0x31U, false)]
    [Arguments(uint.MaxValue, false)]
    public async Task CloudStateMustBeFullyLocal(uint state, bool expected)
    {
        await Assert.That(DriveScan.Eligible(SyntheticPath, FileAttributes.ReparsePoint, _ => state)).IsEqualTo(expected);
        await Assert.That(DriveScan.Eligible(SyntheticPath, FileAttributes.ReparsePoint | FileAttributes.Directory, _ => state)).IsEqualTo(expected);
    }

    /// <summary>Checks all recognized Cloud tags and rejects arbitrary links and junctions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NativeCloudTagFamilyIsRecognized()
    {
        for (uint variant = 0; variant < CloudTagCount; variant++)
        {
            var state = DriveScan.PlaceholderState((uint)FileAttributes.ReparsePoint, 0x9000001A | (variant << 12));
            await Assert.That((state & 1) == 1).IsTrue();
        }

        await Assert.That(DriveScan.PlaceholderState((uint)FileAttributes.ReparsePoint, 0xA0000003)).IsEqualTo(uint.MaxValue);
        await Assert.That(DriveScan.PlaceholderState((uint)FileAttributes.ReparsePoint, 0xA000000C)).IsEqualTo(uint.MaxValue);
        await Assert.That(DriveScan.PlaceholderState((uint)FileAttributes.ReparsePoint, 0)).IsEqualTo(uint.MaxValue);
    }

    /// <summary>Exercises native directory-entry metadata using only an owned temporary directory.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NativeMetadataDoesNotRequireFileContents()
    {
        using var fixture = new DriveScanFixture();
        var file = fixture.File("local.txt");
        await Assert.That(DriveScan.CloudState(file)).IsEqualTo(uint.MaxValue);
        await Assert.That(DriveScan.CloudState(Path.Combine(fixture.Root, "missing"))).IsEqualTo(uint.MaxValue);
    }
}
