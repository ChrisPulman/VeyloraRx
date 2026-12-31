// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Represents the Windows process-session query boundary.</summary>
/// <param name="process">The process identifier.</param>
/// <param name="session">The resulting session identifier.</param>
/// <returns>Whether session identity was read.</returns>
internal delegate bool SessionLookup(uint process, out uint session);
