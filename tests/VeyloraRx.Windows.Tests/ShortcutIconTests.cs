// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies bounded shortcut metadata parsing.</summary>
public sealed class ShortcutIconTests
{
    /// <summary>Header size.</summary>
    private const int HeaderSize = 76;

    /// <summary>Flags offset.</summary>
    private const int FlagsOffset = 20;

    /// <summary>Unicode icon flags.</summary>
    private const uint UnicodeIcon = 192;

    /// <summary>Ansi icon flag.</summary>
    private const uint AnsiIcon = 64;

    /// <summary>Metadata size limit plus one.</summary>
    private const int TooLarge = 65_537;

    /// <summary>Small icon dimension.</summary>
    private const int Pixels = 16;

    /// <summary>Name string flag and identity offset.</summary>
    private const int NameFlag = 4;

    /// <summary>Executable fixture path.</summary>
    private const string Executable = @"C:\app.exe";

    /// <summary>LinkInfo and icon flags.</summary>
    private const uint TargetIconFlags = 66;

    /// <summary>Checks executable identities independently of icon locations.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReadsDefiniteExecutableTargets()
    {
        var path = Path.Combine(Path.GetTempPath(), $"VeyloraRx-target-{Guid.NewGuid():N}.lnk");
        try
        {
            await Assert.That(ShortcutIcon.ExecutableTarget(path)).IsEmpty();
            foreach (var unicode in new[] { false, true })
            {
                var target = unicode ? @"C:\Apps\日本語\app.exe" : @"C:\Apps\Example App\app.EXE";
                await File.WriteAllBytesAsync(path, ExecutableLink(target, unicode));
                await Assert.That(ShortcutIcon.ExecutableTarget(path)).IsEqualTo(target);
                var withIcon = ExecutableLink(target, unicode);
                BinaryPrimitives.WriteUInt32LittleEndian(withIcon.AsSpan(FlagsOffset), TargetIconFlags);
                await File.WriteAllBytesAsync(path, [.. withIcon, 1, 0, (byte)'x']);
                await Assert.That(ShortcutIcon.ExecutableTarget(path)).IsEqualTo(target);
                await Assert.That(ShortcutIcon.Read(path, out _)).IsEqualTo("x");
            }

            foreach (var bytes in InvalidExecutableLinks())
            {
                await File.WriteAllBytesAsync(path, bytes);
                await Assert.That(ShortcutIcon.ExecutableTarget(path)).IsEmpty();
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks accepted metadata and every malformed boundary.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ParsesOnlyShortcutMetadata()
    {
        var path = Path.Combine(Path.GetTempPath(), $"VeyloraRx-link-{Guid.NewGuid():N}.lnk");
        try
        {
            await Assert.That(ShortcutIcon.Read(path, out _)).IsEmpty();
            foreach (var bytes in InvalidHeaders())
            {
                await File.WriteAllBytesAsync(path, bytes);
                await Assert.That(ShortcutIcon.Read(path, out _)).IsEmpty();
            }

            var library = Path.Combine(Environment.SystemDirectory, "shell32.dll");
            foreach (var flags in new[] { UnicodeIcon, AnsiIcon })
            {
                await File.WriteAllBytesAsync(path, StringLink(flags, library));
                await Assert.That(ShortcutIcon.Read(path, out var index)).IsEqualTo(library);
                await Assert.That(index).IsEqualTo(0);
                using var icon = new ApplicationIconSource().Load(null, path, Pixels);
                await Assert.That(icon).IsNotNull();
            }

            foreach (var terminated in new[] { true, false })
            {
                await File.WriteAllBytesAsync(path, TargetLink(library, terminated));
                await Assert.That(ShortcutIcon.Read(path, out _)).IsEqualTo(library);
            }

            foreach (var bytes in InvalidBodies())
            {
                await File.WriteAllBytesAsync(path, bytes);
                await Assert.That(ShortcutIcon.Read(path, out _)).IsEmpty();
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Builds malformed and uncertain executable identities.</summary>
    /// <returns>The fixtures.</returns>
    private static IEnumerable<byte[]> InvalidExecutableLinks()
    {
        const int infoHeader = 80;
        const int infoFlags = 84;
        const int localOffset = 92;
        const int unicodeHeaderSize = 36;
        const uint argumentFlags = 34;
        const uint environmentFlags = 514;
        const uint advertisedFlags = 4098;
        foreach (var flags in new uint[] { 0, argumentFlags, environmentFlags, advertisedFlags, 0x02000002 })
        {
            var bytes = ExecutableLink(Executable, false);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(FlagsOffset), flags);
            yield return bytes;
        }

        foreach (var target in new[]
        {
            string.Empty, @"1:\app.exe", @"CC\app.exe", "C:/app.exe", @"C:\app.dll", @"\\server\app.exe", @"\\?\C:\app.exe", """C:\a"b.exe""", @"C:\a?b.exe", @"C:\%app%.exe",
            "C:\\a\nb.exe", @"C:\café.exe",
        })
        {
            yield return ExecutableLink(target, false);
        }

        foreach (var field in new[] { infoHeader, infoFlags, localOffset })
        {
            var bytes = ExecutableLink(Executable, false);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(field), 0);
            yield return bytes;
        }

        var outside = ExecutableLink(Executable, false);
        BinaryPrimitives.WriteInt32LittleEndian(outside.AsSpan(localOffset), outside.Length);
        yield return outside;
        var shortUnicode = ExecutableLink(string.Empty, false);
        BinaryPrimitives.WriteInt32LittleEndian(shortUnicode.AsSpan(infoHeader), unicodeHeaderSize);
        yield return shortUnicode;
        var unterminated = ExecutableLink(Executable, false);
        unterminated[^1] = (byte)'x';
        yield return unterminated;
        var unterminatedUnicode = ExecutableLink(Executable, true);
        unterminatedUnicode[^sizeof(char)] = (byte)'x';
        yield return unterminatedUnicode;
        var brokenIcon = ExecutableLink(Executable, false);
        BinaryPrimitives.WriteUInt32LittleEndian(brokenIcon.AsSpan(FlagsOffset), TargetIconFlags);
        yield return [.. brokenIcon, 1, 0];
    }

    /// <summary>Creates a local executable LinkInfo block.</summary>
    /// <param name="target">Executable path.</param>
    /// <param name="unicode">Whether to use Unicode metadata.</param>
    /// <returns>Shortcut bytes.</returns>
    private static byte[] ExecutableLink(string target, bool unicode)
    {
        const int basicSize = 28;
        const int unicodeSize = 36;
        const int infoHeaderOffset = 4;
        const int infoFlagsOffset = 8;
        const int ansiOffset = 16;
        const int unicodeOffset = 28;
        const uint linkInfo = 2;
        var size = unicode ? unicodeSize : basicSize;
        var bytes = (unicode ? Encoding.Unicode : Encoding.Latin1).GetBytes(target + '\0');
        var block = new byte[size];
        BinaryPrimitives.WriteInt32LittleEndian(block, size + bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(infoHeaderOffset), size);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(infoFlagsOffset), 1);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(unicode ? unicodeOffset : ansiOffset), size);
        return [.. Header(linkInfo), .. block, .. bytes];
    }

    /// <summary>Creates invalid file envelopes.</summary>
    /// <returns>The fixtures.</returns>
    private static IEnumerable<byte[]> InvalidHeaders()
    {
        yield return [];
        yield return new byte[TooLarge];
        yield return new byte[HeaderSize];
        var badIdentity = Header(0);
        badIdentity[4] = 0;
        yield return badIdentity;
    }

    /// <summary>Creates invalid or empty optional blocks.</summary>
    /// <returns>The fixtures.</returns>
    private static IEnumerable<byte[]> InvalidBodies()
    {
        const int idList = 1;
        const int linkInfo = 2;
        const int countBytes = 2;
        const int minimumLinkInfo = 28;
        const int badLinkSize = 100;
        yield return Header(0);
        yield return Header(idList);
        yield return Header(linkInfo);
        yield return [.. Header(idList), 0, 0];
        yield return [.. Header(linkInfo), .. new byte[minimumLinkInfo]];
        var oversized = new byte[minimumLinkInfo];
        BinaryPrimitives.WriteInt32LittleEndian(oversized, badLinkSize);
        yield return [.. Header(linkInfo), .. oversized];
        BinaryPrimitives.WriteInt32LittleEndian(oversized, minimumLinkInfo);
        yield return [.. Header(linkInfo), .. oversized];
        yield return [.. Header(AnsiIcon), 1, 0];
        yield return [.. Header(UnicodeIcon), 1, 0];
        yield return [.. Header(AnsiIcon | NameFlag), .. new byte[countBytes], 0, 0];
        yield return [.. Header(UnicodeIcon | NameFlag), .. new byte[countBytes], 0, 0];
    }

    /// <summary>Creates a valid fixed header.</summary>
    /// <param name="flags">Flags.</param>
    /// <returns>The header.</returns>
    private static byte[] Header(uint flags)
    {
        var result = new byte[HeaderSize];
        BinaryPrimitives.WriteInt32LittleEndian(result, HeaderSize);
        _ = new Guid("00021401-0000-0000-C000-000000000046").TryWriteBytes(result.AsSpan(NameFlag));
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(FlagsOffset), flags);
        return result;
    }

    /// <summary>Creates counted icon location data.</summary>
    /// <param name="flags">String encoding flags.</param>
    /// <param name="value">Icon location.</param>
    /// <returns>The shortcut bytes.</returns>
    private static byte[] StringLink(uint flags, string value)
    {
        var count = new byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(count, (ushort)value.Length);
        return [.. Header(flags), .. count, .. (flags == UnicodeIcon ? Encoding.Unicode : Encoding.Latin1).GetBytes(value)];
    }

    /// <summary>Creates a local LinkInfo block.</summary>
    /// <param name="target">Local target.</param>
    /// <param name="terminated">Whether to terminate it.</param>
    /// <returns>The shortcut bytes.</returns>
    private static byte[] TargetLink(string target, bool terminated)
    {
        const int minimumLinkInfo = 28;
        const int localOffset = 16;
        const uint linkFlag = 2;
        var bytes = Encoding.Latin1.GetBytes(terminated ? $"{target}\0" : target);
        var block = new byte[minimumLinkInfo];
        BinaryPrimitives.WriteInt32LittleEndian(block, minimumLinkInfo + bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(localOffset), minimumLinkInfo);
        return [.. Header(linkFlag), .. block, .. bytes];
    }
}
