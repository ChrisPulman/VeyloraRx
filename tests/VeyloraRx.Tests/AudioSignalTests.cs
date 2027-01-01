// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Exercises the real native callback vtable and COM ownership.</summary>
public sealed class AudioSignalTests
{
    /// <summary>Checks both supported interfaces, errors, reference counts and late notifications.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task InterfaceAndLifetime()
    {
        const uint TwoReferences = 2;
        var calls = 0;
        var signal = new AudioSignal(() => calls++);
        var pointer = signal.Pointer;
        var results = Exercise(pointer, signal);
        await Assert.That(pointer).IsNotEqualTo((nint)0);
        await Assert.That(results.UnknownStatus).IsEqualTo(0);
        await Assert.That(results.UnknownPointer).IsTrue();
        await Assert.That(results.CallbackStatus).IsEqualTo(0);
        await Assert.That(results.CallbackPointer).IsTrue();
        await Assert.That(results.UnsupportedStatus).IsEqualTo(unchecked((int)0x80004002));
        await Assert.That(results.UnsupportedPointer).IsTrue();
        await Assert.That(results.NullIdStatus).IsEqualTo(unchecked((int)0x80004003));
        await Assert.That(results.NullResultStatus).IsEqualTo(unchecked((int)0x80004003));
        await Assert.That(results.FirstRelease).IsEqualTo(TwoReferences);
        await Assert.That(results.SecondRelease).IsEqualTo(1U);
        await Assert.That(results.Added).IsEqualTo(TwoReferences);
        await Assert.That(results.NotifyStatus).IsEqualTo(0);
        await Assert.That(results.LateStatus).IsEqualTo(0);
        await Assert.That(results.LastRelease).IsEqualTo(0U);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(signal.Pointer).IsEqualTo((nint)0);
    }

    /// <summary>Checks that a failing wake action never escapes the native call.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExceptionsStayInsideTheCallback()
    {
        using var signal = new AudioSignal(static () => throw new InvalidOperationException());
        await Assert.That(Notify(signal.Pointer)).IsEqualTo(unchecked((int)0x80004005));
    }

    /// <summary>Rejects a missing wake action.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task RequiresAction() =>
        await Assert.That(static () => new AudioSignal(null!)).Throws<ArgumentNullException>();

    /// <summary>Releases the native allocation if allocating its managed handle fails.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task HandleAllocationFailure() =>
        await Assert.That(static () => new AudioSignal(static () => { }, static _ => throw new InvalidOperationException())).Throws<InvalidOperationException>();

    /// <summary>Calls the native COM interface and retains a reference through disposal.</summary>
    /// <param name="pointer">Borrowed callback pointer.</param>
    /// <param name="signal">Owner of the callback.</param>
    /// <returns>The recorded statuses and reference counts.</returns>
    private static unsafe Results Exercise(nint pointer, AudioSignal signal)
    {
        var table = *(nint**)pointer;
        var query = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)table[0];
        var add = (delegate* unmanaged[Stdcall]<nint, uint>)table[1];
        var release = (delegate* unmanaged[Stdcall]<nint, uint>)table[2];
        var notify = (delegate* unmanaged[Stdcall]<nint, nint, int>)table[3];
        var unknown = new Guid("00000000-0000-0000-C000-000000000046");
        var callback = new Guid("657804FA-D6AD-4496-8A60-352752AF4F89");
        var unsupported = Guid.Empty;
        nint first = 0;
        nint second = 0;
        nint other = 1;
        var unknownStatus = query(pointer, &unknown, &first);
        var callbackStatus = query(pointer, &callback, &second);
        var unsupportedStatus = query(pointer, &unsupported, &other);
        var nullIdStatus = query(pointer, null, &other);
        var nullResultStatus = query(pointer, &unknown, null);
        var firstRelease = release(pointer);
        var secondRelease = release(pointer);
        var added = add(pointer);
        var notifyStatus = notify(pointer, 1);
        signal.Dispose();
        signal.Dispose();
        var lateStatus = notify(pointer, 0);
        var lastRelease = release(pointer);
        return new(
        unknownStatus,
        first == pointer,
        callbackStatus,
        second == pointer,
        unsupportedStatus,
        Volatile.Read(ref other) == 0,
        nullIdStatus,
        nullResultStatus,
        firstRelease,
        secondRelease,
        added,
        notifyStatus,
        lateStatus,
        lastRelease);
    }

    /// <summary>Calls OnNotify through the native vtable.</summary>
    /// <param name="pointer">Borrowed callback pointer.</param>
    /// <returns>The COM status.</returns>
    private static unsafe int Notify(nint pointer)
    {
        var table = *(nint**)pointer;
        return ((delegate* unmanaged[Stdcall]<nint, nint, int>)table[3])(pointer, 0);
    }

    /// <summary>Holds the results of native method calls.</summary>
    /// <param name="UnknownStatus">IUnknown query status.</param>
    /// <param name="UnknownPointer">IUnknown query pointer.</param>
    /// <param name="CallbackStatus">Callback query status.</param>
    /// <param name="CallbackPointer">Callback query pointer.</param>
    /// <param name="UnsupportedStatus">Unsupported interface status.</param>
    /// <param name="UnsupportedPointer">Unsupported interface output.</param>
    /// <param name="NullIdStatus">Null identifier status.</param>
    /// <param name="NullResultStatus">Null result status.</param>
    /// <param name="FirstRelease">First release count.</param>
    /// <param name="SecondRelease">Second release count.</param>
    /// <param name="Added">Retained reference count.</param>
    /// <param name="NotifyStatus">Notification status.</param>
    /// <param name="LateStatus">Late notification status.</param>
    /// <param name="LastRelease">Final release count.</param>
    private readonly record struct Results(
        int UnknownStatus,
        bool UnknownPointer,
        int CallbackStatus,
        bool CallbackPointer,
        int UnsupportedStatus,
        bool UnsupportedPointer,
        int NullIdStatus,
        int NullResultStatus,
        uint FirstRelease,
        uint SecondRelease,
        uint Added,
        int NotifyStatus,
        int LateStatus,
        uint LastRelease);
}
