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

using NoMercy.Data.Activity;
using NoMercy.Database.Models.Users;
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;

namespace NoMercy.Service.Activity;

/// <summary>
/// A stored row goes to the owner room on /realtime, and every activity page slot asks again;
/// the page itself decides which rows a non-owner may see.
/// </summary>
public sealed class ActivityRealtime(IRealtimePublisher publisher, IChangePublisher changes)
    : IActivityHubBroadcaster
{
    public const string Event = "ActivityLogged";

    public async Task BroadcastAsync(ActivityLog row, CancellationToken ct = default)
    {
        await publisher.ToRoom(RoomNames.Activity, Event, row);
        await changes.ToEveryone(Change.Of<ActivityLog>());
    }
}
