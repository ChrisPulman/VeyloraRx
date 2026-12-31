// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Describes a keyboard input without native layout dependencies.</summary>
/// <param name="VirtualKey">The virtual key code.</param>
/// <param name="KeyUp">Whether the event releases a key.</param>
/// <param name="Extended">Whether the key has an extended scan-code prefix.</param>
internal readonly record struct DesktopKey(ushort VirtualKey, bool KeyUp, bool Extended);
