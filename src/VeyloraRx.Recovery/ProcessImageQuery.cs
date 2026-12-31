// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Recovery;

/// <summary>Represents the bounded Windows process-image query boundary.</summary>
/// <param name="process">The owned query handle.</param>
/// <param name="flags">The path format flags.</param>
/// <param name="buffer">The caller-owned UTF-16 buffer.</param>
/// <param name="length">The buffer capacity and result length.</param>
/// <returns>Whether the process image was read.</returns>
internal unsafe delegate bool ProcessImageQuery(SafeProcessHandle process, uint flags, char* buffer, ref uint length);
