// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Verifies lifetime identity before a journal can restore a native surface.</summary>
public interface IRecoveryJournalPlatform
{
    /// <summary>Gets the current interactive session.</summary>
    int SessionId { get; }

    /// <summary>Tests whether the exact recorded owner is still alive.</summary>
    /// <param name="owner">The recorded owner.</param>
    /// <returns>Whether recovery must leave the live owner alone.</returns>
    bool IsAlive(RecoveryOwner owner);

    /// <summary>Tests the taskbar lifetime and class before mutation.</summary>
    /// <param name="window">The recorded identity.</param>
    /// <returns>Whether the current window is the exact recorded Explorer surface.</returns>
    bool Matches(RecoveryWindowIdentity window);

    /// <summary>Confirms that a mismatching surface no longer exists. An uncertain identity remains pending.</summary>
    /// <param name="window">The recorded identity.</param>
    /// <returns>True only if the original taskbar cannot be restored.</returns>
    bool IsGone(RecoveryWindowIdentity window) => !IsAlive(window.Explorer);

    /// <summary>Changes only the verified taskbar visibility and confirms the postcondition.</summary>
    /// <param name="window">The recorded identity.</param>
    /// <param name="visible">The required visibility.</param>
    /// <returns>Whether the operation succeeded.</returns>
    bool SetVisible(RecoveryWindowIdentity window, bool visible);
}
