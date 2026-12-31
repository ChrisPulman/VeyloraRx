// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks the x64 object manager layout used in each handle-relative file open.</summary>
public sealed class NtfsLayoutTests
{
    /// <summary>Expected native string size.</summary>
    private const int StringSize = 16;

    /// <summary>Expected object attributes size.</summary>
    private const int AttributesSize = 48;

    /// <summary>Length sentinel.</summary>
    private const ushort Length = 2;

    /// <summary>Capacity sentinel.</summary>
    private const ushort Capacity = 4;

    /// <summary>Parent sentinel.</summary>
    private const nint Parent = 2;

    /// <summary>Name sentinel.</summary>
    private const nint Name = 3;

    /// <summary>Flags sentinel.</summary>
    private const int Flags = 4;

    /// <summary>Security sentinel.</summary>
    private const nint Security = 5;

    /// <summary>Quality sentinel.</summary>
    private const nint Quality = 6;

    /// <summary>Confirms that native offsets decode into the intended fields.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsNativeLayout()
    {
        var layout = ReadLayout();
        await Assert.That(layout.StringSize).IsEqualTo(StringSize);
        await Assert.That(layout.AttributesSize).IsEqualTo(AttributesSize);
        await Assert.That(layout.Length).IsEqualTo(Length);
        await Assert.That(layout.Capacity).IsEqualTo(Capacity);
        await Assert.That(layout.Text).IsEqualTo((nint)1);
        await Assert.That(layout.Size).IsEqualTo(AttributesSize);
        await Assert.That(layout.Parent).IsEqualTo(Parent);
        await Assert.That(layout.Name).IsEqualTo(Name);
        await Assert.That(layout.Flags).IsEqualTo((uint)Flags);
        await Assert.That(layout.Security).IsEqualTo(Security);
        await Assert.That(layout.Quality).IsEqualTo(Quality);
    }

    /// <summary>Decodes independent native buffers without dereferencing their pointer sentinels.</summary>
    /// <returns>Decoded fields and actual structure sizes.</returns>
    /// <exception cref="InvalidDataException">The native structures do not fit the x64 fixture.</exception>
    private static unsafe (int StringSize, int AttributesSize, ushort Length, ushort Capacity, nint Text, int Size, nint Parent, nint Name, uint Flags, nint Security, nint Quality) ReadLayout()
    {
        const int PackedLengths = 0x00040002;
        if (sizeof(NtfsAccess.ObjectAttributes) != AttributesSize || sizeof(NtfsAccess.UnicodeString) != StringSize || !Environment.Is64BitProcess)
        {
            throw new InvalidDataException("Unexpected native structure sizes.");
        }

        nint* rawName = stackalloc nint[] { PackedLengths, 1 };
        nint* rawAttributes = stackalloc nint[] { AttributesSize, Parent, Name, Flags, Security, Quality };
        var name = *(NtfsAccess.UnicodeString*)rawName;
        var data = *(NtfsAccess.ObjectAttributes*)rawAttributes;
        return (sizeof(NtfsAccess.UnicodeString), sizeof(NtfsAccess.ObjectAttributes), name.Length, name.Capacity,
            (nint)name.Text, data.Size, data.Parent, (nint)data.Name, data.Flags, data.Security, data.Quality);
    }
}
