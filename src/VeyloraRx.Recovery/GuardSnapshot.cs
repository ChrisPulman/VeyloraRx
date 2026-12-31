// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.MemoryMappedFiles;

namespace VeyloraRx.Recovery;

/// <summary>Shares an exact pre-mutation identity set and a serialized recovery marker between peers.</summary>
[System.Diagnostics.DebuggerDisplay("Windows = {Windows.Length}, Pending = {Pending}")]
internal sealed class GuardSnapshot : IDisposable
{
    /// <summary>Rejects handle-only snapshots from a different build.</summary>
    private const int Signature = 0x46525832;

    /// <summary>One handle, one process identity and one taskbar role.</summary>
    private const int RecordBytes = 28;

    /// <summary>Two fixed integers, the recovery flag and the owner identity.</summary>
    private const int HeaderBytes = 32;

    /// <summary>Byte offset of the intent flag, accessed under the journal mutex.</summary>
    private const int Intent = 8;

    /// <summary>Byte offset of the verified host lifetime.</summary>
    private const int Host = 16;

    /// <summary>Offset of the session identifier within a process identity.</summary>
    private const int Session = 12;

    /// <summary>Offset of the primary or secondary role within a taskbar record.</summary>
    private const int Role = 24;

    /// <summary>Kept open by both processes even if the other process exits.</summary>
    private readonly MemoryMappedViewAccessor _view;

    /// <summary>Initializes a new instance of the <see cref="GuardSnapshot"/> class.</summary>
    /// <param name="file">Session-local handshake mapping.</param>
    /// <param name="owner">The independently identified host.</param>
    internal GuardSnapshot(MemoryMappedFile file, RecoveryOwner owner)
    {
        _view = file.CreateViewAccessor(0, RecoveryConstants.SnapshotBytes);
        Owner = owner;
    }

    /// <summary>Gets the local observation of the host lifetime.</summary>
    internal RecoveryOwner Owner { get; }

    /// <summary>Gets the local identity copy, independent of later mapping changes.</summary>
    internal RecoveryWindowIdentity[] Windows { get; private set; } = [];

    /// <summary>Gets or sets a value indicating whether a prepared mutation can require recovery.</summary>
    internal bool Pending
    {
        get => _view.ReadInt32(Intent) != 0;
        set => _view.Write(Intent, value ? 1 : 0);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _view.Dispose();

    /// <summary>Publishes the guard's original observations before readiness is signalled.</summary>
    /// <param name="windows">Captured visible taskbars.</param>
    /// <returns>Whether the mapping received a usable snapshot.</returns>
    internal bool Publish(RecoveryWindowIdentity[] windows)
    {
        if (windows.Length is 0 or > RecoveryConstants.MaximumTaskbars)
        {
            return false;
        }

        Windows = windows;
        WriteOwner(Host, Owner);
        for (var index = 0; index < windows.Length; index++)
        {
            var offset = HeaderBytes + (index * RecordBytes);
            var item = windows[index];
            _view.Write(offset, item.Handle);
            WriteOwner(offset + sizeof(long), item.Explorer);
            _view.Write(offset + Role, item.Secondary ? 1 : 0);
        }

        _view.Write(sizeof(int), windows.Length);
        _view.Write(0, Signature);
        return true;
    }

    /// <summary>Accepts only a fresh snapshot matching this process lifetime and a second local capture.</summary>
    /// <param name="native">Native process identity reader.</param>
    /// <returns>Whether the peers agree on all original identities.</returns>
    internal bool Accept(RecoveryNativeOperations native)
    {
        var count = _view.ReadInt32(sizeof(int));
        if (!ValidHeader(count))
        {
            return false;
        }

        var handles = new nint[count];
        for (var index = 0; index < count; index++)
        {
            handles[index] = (nint)_view.ReadInt64(HeaderBytes + (index * RecordBytes));
        }

        var local = native.CaptureSnapshot(handles);
        if (local.Length != count)
        {
            return false;
        }

        for (var index = 0; index < count; index++)
        {
            var offset = HeaderBytes + (index * RecordBytes);
            var item = local[index];
            if (item.Explorer != ReadOwner(offset + sizeof(long)) || _view.ReadInt32(offset + Role) != (item.Secondary ? 1 : 0))
            {
                return false;
            }
        }

        Windows = local;
        return true;
    }

    /// <summary>Checks the protocol, bounds, owner and freshness before allocating.</summary>
    /// <param name="count">Number of shared records.</param>
    /// <returns>Whether this is the expected initial publication.</returns>
    private bool ValidHeader(int count) =>
        _view.ReadInt32(0) == Signature && count is > 0 and <= RecoveryConstants.MaximumTaskbars && ReadOwner(Host) == Owner && !Pending;

    /// <summary>Writes explicit fixed-width fields independently of CLR structure padding.</summary>
    /// <param name="offset">Record offset.</param>
    /// <param name="owner">Process lifetime.</param>
    private void WriteOwner(int offset, RecoveryOwner owner)
    {
        _view.Write(offset, owner.CreationTicks);
        _view.Write(offset + sizeof(long), owner.ProcessId);
        _view.Write(offset + Session, owner.SessionId);
    }

    /// <summary>Reads the exact process identity.</summary>
    /// <param name="offset">Record offset.</param>
    /// <returns>Process lifetime.</returns>
    private RecoveryOwner ReadOwner(int offset) =>
        new(_view.ReadInt32(offset + sizeof(long)), _view.ReadInt64(offset), _view.ReadInt32(offset + Session));
}
