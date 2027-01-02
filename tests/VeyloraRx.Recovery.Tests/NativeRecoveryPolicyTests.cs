// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Verifies native taskbar policies through bounded adapters without modifying any real taskbar.</summary>
public class NativeRecoveryPolicyTests
{
    /// <summary>First distinct secondary handle in synthetic window lists.</summary>
    private const int Secondary = 2;

    /// <summary>Discovery includes only identities whose original visibility satisfies the requested snapshot.</summary>
    /// <param name="visibleOnly">Whether only visible surfaces are captured.</param>
    /// <param name="verified">Whether the identity is trusted.</param>
    /// <param name="visible">The observed original visibility.</param>
    /// <param name="expected">The number of allowlisted surfaces.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, false, 2)]
    [Arguments(true, true, true, 2)]
    [Arguments(true, true, false, 0)]
    [Arguments(false, false, true, 0)]
    public async Task DiscoveryPolicy(bool visibleOnly, bool verified, bool visible, int expected)
    {
        var windows = NativeMethods.FindTaskbars(visibleOnly, static (_, after, name, _) => after == 0 ? name.Length : 0, _ => verified, _ => visible);
        await Assert.That(windows.Length).IsEqualTo(expected);
    }

    /// <summary>Checks a shared discovery budget across both taskbar classes before any identity checks.</summary>
    /// <param name="extra">Whether the secondary list exceeds the remaining capacity.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TaskbarCapacity(bool extra)
    {
        const int ClassCount = 2;
        const int Limit = RecoveryConstants.MaximumTaskbars;
        var calls = 0;
        var checks = 0;
        Func<nint, nint, string, string?, nint> find = (_, after, name, _) =>
        {
            calls++;
            if (name == "Shell_TrayWnd")
            {
                return after == 0 ? 1 : 0;
            }

            var next = after == 0 ? Secondary : after + 1;
            return next <= (extra ? Limit + 1 : Limit) ? next : 0;
        };

        var windows = NativeMethods.FindTaskbars(
            true,
            find,
            _ =>
            {
                checks++;
                return true;
            },
            static _ => true);
        await Assert.That(calls).IsEqualTo(Limit + ClassCount);
        await Assert.That(checks).IsEqualTo(extra ? 0 : Limit);
        await Assert.That(windows.Length).IsEqualTo(checks);
        if (extra)
        {
            return;
        }

        await Assert.That(windows[0]).IsEqualTo((nint)1);
        await Assert.That(windows[^1]).IsEqualTo((nint)Limit);
    }

    /// <summary>Rejects cycles before a hidden candidate can be filtered out.</summary>
    /// <param name="secondary">Whether a primary handle reappears in the secondary list.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RepeatedTaskbar(bool secondary)
    {
        const int ExpectedCalls = 3;
        var calls = 0;
        Func<nint, nint, string, string?, nint> find = (_, _, _, _) =>
        {
            calls++;
            return calls switch
            {
                1 or ExpectedCalls => 1,
                Secondary => secondary ? 0 : Secondary,
                _ => throw new InvalidOperationException("Enumeration continued after a repeated handle."),
            };
        };

        var windows = NativeMethods.FindTaskbars(true, find, static _ => true, static window => window != 1);
        await Assert.That(calls).IsEqualTo(ExpectedCalls);
        await Assert.That(windows).IsEmpty();
    }

    /// <summary>Restoration applies only to surviving exact identities and preserves failed postconditions.</summary>
    /// <param name="success">Whether the simulated Windows mutation succeeds.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RestorationPolicy(bool success)
    {
        var restored = NativeMethods.RestoreTaskbars([0, 1], static window => window != 0, (_, _) => success);
        await Assert.That(restored).IsEqualTo(success);
    }

    /// <summary>Visibility is accepted only after identity validation, request success and observed confirmation.</summary>
    /// <param name="visible">The desired visibility.</param>
    /// <param name="verified">Whether the identity is trusted.</param>
    /// <param name="requested">Whether Windows accepts the request.</param>
    /// <param name="observed">The independently observed visibility.</param>
    /// <param name="expected">The required operation result.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false, true, true, false)]
    [Arguments(true, true, false, true, false)]
    [Arguments(false, true, true, false, true)]
    [Arguments(true, true, true, true, true)]
    [Arguments(true, true, true, false, false)]
    public async Task VisibilityPostcondition(bool visible, bool verified, bool requested, bool observed, bool expected)
    {
        var result = NativeMethods.SetTaskbarVisibility(1, visible, _ => verified, (_, _) => requested, _ => observed, static _ => { });
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Process image errors fail closed and both allowlisted taskbar classes are checked through the native ABI boundary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ProcessAndClassQueriesFailClosed()
    {
        var values = QueryCases();
        await Assert.That(values.InvalidProcess).IsFalse();
        await Assert.That(values.QueryFailure).IsFalse();
        await Assert.That(values.OwnImage).IsFalse();
        await Assert.That(values.Primary).IsTrue();
        await Assert.That(values.Secondary).IsTrue();
        await Assert.That(values.WrongClass).IsFalse();
        await Assert.That(values.WrongImage).IsFalse();
    }

    /// <summary>Checks class reuse separately from failed native queries.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task TaskbarRoleReuse()
    {
        var identity = new RecoveryWindowIdentity(1, new(1, 1, 0), false);
        bool? primary;
        bool? secondary;
        bool? reused;
        bool? unknown;
        unsafe
        {
            primary = NativeMethods.TaskbarClassMatches(identity, PrimaryClass);
            secondary = NativeMethods.TaskbarClassMatches(identity with { Secondary = true }, SecondaryClass);
            reused = NativeMethods.TaskbarClassMatches(identity, SecondaryClass);
            unknown = NativeMethods.TaskbarClassMatches(identity, static (_, _, _) => 0);
        }

        await Assert.That(primary).IsTrue();
        await Assert.That(secondary).IsTrue();
        await Assert.That(reused).IsFalse();
        await Assert.That(unknown).IsNull();
    }

    /// <summary>Exercises bounded unsafe query buffers before returning managed test results.</summary>
    /// <returns>The independently observed identity decisions.</returns>
    private static unsafe (bool InvalidProcess, bool QueryFailure, bool OwnImage, bool Primary, bool Secondary, bool WrongClass, bool WrongImage) QueryCases()
    {
        using var current = Process.GetCurrentProcess();
        var shell = NativeMethods.GetShellWindow();
        var invalid = NativeMethods.IsExplorerProcess(0);
        var failure = NativeMethods.IsExplorerProcess(
            (uint)current.Id,
            NativeMethods.OpenProcess,
            static (SafeProcessHandle _, uint _, char* _, ref uint _) => false);
        var own = NativeMethods.IsExplorerProcess((uint)current.Id);
        var primary = NativeMethods.IsExplorerTaskbar(shell, static _ => true, PrimaryClass);
        var secondary = NativeMethods.IsExplorerTaskbar(shell, static _ => true, SecondaryClass);
        var wrongClass = NativeMethods.IsExplorerTaskbar(shell);
        var wrongImage = NativeMethods.IsExplorerTaskbar(shell, static _ => false, PrimaryClass);
        return (invalid, failure, own, primary, secondary, wrongClass, wrongImage);
    }

    /// <summary>Writes one allowlisted primary class into the caller-owned fake ABI buffer.</summary>
    /// <param name="window">The borrowed test query target.</param>
    /// <param name="buffer">The bounded native buffer.</param>
    /// <param name="capacity">The available character count.</param>
    /// <returns>The copied character count.</returns>
    private static unsafe int PrimaryClass(nint window, char* buffer, int capacity)
    {
        const string Name = "Shell_TrayWnd";
        Name.AsSpan().CopyTo(new(buffer, capacity));
        return Name.Length;
    }

    /// <summary>Writes one allowlisted secondary class into the caller-owned fake ABI buffer.</summary>
    /// <param name="window">The borrowed test query target.</param>
    /// <param name="buffer">The bounded native buffer.</param>
    /// <param name="capacity">The available character count.</param>
    /// <returns>The copied character count.</returns>
    private static unsafe int SecondaryClass(nint window, char* buffer, int capacity)
    {
        const string Name = "Shell_SecondaryTrayWnd";
        Name.AsSpan().CopyTo(new(buffer, capacity));
        return Name.Length;
    }
}
