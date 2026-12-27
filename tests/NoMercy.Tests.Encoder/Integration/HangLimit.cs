// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

namespace NoMercy.Tests.Encoder.Integration;

/// <summary>
/// How long a test waits before it calls a real encode stuck. It says nothing about
/// speed: a busy CI machine needs minutes for work that takes seconds.
/// </summary>
internal static class HangLimit
{
    public static readonly TimeSpan RealEncode = TimeSpan.FromMinutes(20);
}
