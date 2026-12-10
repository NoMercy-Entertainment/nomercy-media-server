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

using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Users;

/// <summary>The commands sent to a user room: a synced setting changed on one of the user's devices.</summary>
public sealed class UserRealtime(IRealtimePublisher publisher, SyncedSettings settings, RealtimeOptions options)
    : IRealtimeFeature
{
    public string Kind => RoomNames.UserKind;

    public Task<RealtimeReply> Handle(RealtimeCaller caller, string connectionId, Envelope envelope) =>
        Task.FromResult(RealtimeReply.Refused(new Problem { Status = 501, Title = "Not built yet" }));

    public IReadOnlyList<Envelope> CatchUp(RealtimeCaller caller, string room, long seen) => [];
}
