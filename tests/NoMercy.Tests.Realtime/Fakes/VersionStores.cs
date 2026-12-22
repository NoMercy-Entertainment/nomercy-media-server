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

using Microsoft.Extensions.Time.Testing;
using NoMercy.Realtime;
using NoMercy.Realtime.Resync;

namespace NoMercy.Tests.Realtime.Fakes;

internal static class VersionStores
{
    /// <summary>A store whose clock stands at the epoch, so the first message of a room is version 1.</summary>
    public static VersionStore CountingFromOne(RealtimeOptions? options = null) =>
        new(options ?? new(), new FakeTimeProvider(DateTimeOffset.UnixEpoch));
}
