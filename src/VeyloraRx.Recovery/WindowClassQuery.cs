// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Represents the bounded Windows window-class query boundary.</summary>
/// <param name="window">The borrowed window handle.</param>
/// <param name="buffer">The caller-owned UTF-16 buffer.</param>
/// <param name="capacity">The buffer character capacity.</param>
/// <returns>The copied character count.</returns>
internal unsafe delegate int WindowClassQuery(nint window, char* buffer, int capacity);
