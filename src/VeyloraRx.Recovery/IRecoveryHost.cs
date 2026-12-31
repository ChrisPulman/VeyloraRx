// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Owns host recovery lifetime and supports explicit cold-start restoration.</summary>
public interface IRecoveryHost : IRecoveryPlatform, IDisposable
{
    /// <summary>Recovers only the current session's verified stale transaction.</summary>
    /// <returns>Whether native access is available with no unresolved stale transaction.</returns>
    bool RestoreExplorer();
}
