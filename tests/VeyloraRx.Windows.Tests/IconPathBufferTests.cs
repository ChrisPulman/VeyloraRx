// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Validates icon ancestors on private fixture trees.</summary>
public sealed class IconPathBufferTests
{
    /// <summary>Checks short and extended paths without per-parent allocations.</summary>
    /// <param name="depth">Number of child directories.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(12)]
    public async Task ValidatesDeepIcons(int depth)
    {
        const int Samples = 32;
        var root = Directory.CreateTempSubdirectory("VeyloraRx-icon-path-");
        try
        {
            var folder = root.FullName;
            for (var level = 0; level < depth; level++)
            {
                folder = Path.Join(folder, "Folder containing spaces");
            }

            var file = Path.Join(folder, "Report.pdf");
            await Assert.That(ApplicationIconApi.IsLocalPath(file)).IsFalse();
            _ = Directory.CreateDirectory(folder);
            await Assert.That(ApplicationIconApi.IsLocalPath(file)).IsFalse();
            await File.WriteAllTextAsync(file, string.Empty);
            var valid = ApplicationIconApi.IsLocalPath(file);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var iteration = 0; iteration < Samples; iteration++)
            {
                valid &= ApplicationIconApi.IsLocalPath(file);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(valid).IsTrue();
            await Assert.That(allocated).IsEqualTo(0L);
            await Assert.That(ApplicationIconApi.IsLocalPath($"{file}\0tail")).IsFalse();
            File.SetAttributes(file, FileAttributes.Offline);
            await Assert.That(ApplicationIconApi.IsLocalPath(file)).IsFalse();
        }
        finally
        {
            root.Delete(true);
        }
    }
}
