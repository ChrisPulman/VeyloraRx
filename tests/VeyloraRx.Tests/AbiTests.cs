// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace VeyloraRx.Tests;

/// <summary>Verifies that raw system buffers preserve the Windows x64 message and drawing ABI.</summary>
public sealed class AbiTests
{
    /// <summary>Checks the x64 MSG payload offsets and signed desktop coordinates.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MessageCoordinates()
    {
        const int Size = 48;
        const int Data = 24;
        const int Time = 32;
        const int X = 36;
        const int Y = 40;
        const int Reserved = 44;
        const long Token = 0x123456789;
        const int Left = -1920;
        const int Top = -300;
        var msg = new NativeMessage { Data = unchecked((nint)Token), Time = uint.MaxValue, X = Left, Y = Top, Private = 1 };
        var bytes = MemoryMarshal.AsBytes(new[] { msg }.AsSpan()).ToArray();
        await Assert.That(bytes.Length).IsEqualTo(Size);
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(Data))).IsEqualTo(Token);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(Time))).IsEqualTo(uint.MaxValue);
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(X))).IsEqualTo(Left);
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(Y))).IsEqualTo(Top);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(Reserved))).IsEqualTo(1U);
    }

    /// <summary>Checks the owner-draw action mask and full-width item payload.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DrawItemPayload()
    {
        const int Size = 64;
        const int Action = 12;
        const int Data = 56;
        var item = new DrawRequest { Action = 1, Data = nuint.MaxValue };
        var bytes = MemoryMarshal.AsBytes(new[] { item }.AsSpan()).ToArray();
        await Assert.That(bytes.Length).IsEqualTo(Size);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(Action))).IsEqualTo(1U);
        await Assert.That(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(Data))).IsEqualTo(ulong.MaxValue);
    }

    /// <summary>Checks the optional file class pointer lies between the path and dialog flags.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ApplicationPickerStructure()
    {
        const int PickerSize = 24;
        const int ClassOffset = 8;
        var info = new ShellLaunch.OpenAsInfo { ClassName = ClassOffset };
        var bytes = MemoryMarshal.AsBytes(new[] { info }.AsSpan()).ToArray();
        await Assert.That(bytes.Length).IsEqualTo(PickerSize);
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(ClassOffset))).IsEqualTo((long)ClassOffset);
    }

    /// <summary>Verifies pointer placement for default verbs, parameters and working directory.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task LaunchStructure()
    {
        const int Size = 112;
        const int Verb = 16;
        const int Parameters = 32;
        const int DirectoryOffset = 40;
        var bytes = LaunchBytes();
        await Assert.That(bytes.Length).IsEqualTo(Size);
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(Verb))).IsEqualTo((long)Verb);
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(Parameters))).IsEqualTo((long)Parameters);
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(DirectoryOffset))).IsEqualTo((long)DirectoryOffset);
    }

    /// <summary>Places distinct pointer markers in memory without calling the shell.</summary>
    /// <returns>The native byte layout.</returns>
    private static byte[] LaunchBytes()
    {
        const int Verb = 16;
        const int Parameters = 32;
        const int DirectoryOffset = 40;
        var info = new ShellLaunch.ExecuteInfo { Verb = Verb, Parameters = Parameters, Directory = DirectoryOffset };
        return MemoryMarshal.AsBytes(new[] { info }.AsSpan()).ToArray();
    }
}
