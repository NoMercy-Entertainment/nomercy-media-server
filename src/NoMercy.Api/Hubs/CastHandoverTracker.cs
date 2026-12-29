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

using System.Collections.Concurrent;
using NoMercy.Networking.Devices;

namespace NoMercy.Api.Hubs;

/// <summary>Keeps the newest open hand-off of each user, so an older wait cannot act.</summary>
internal sealed class CastHandoverTracker
{
    private readonly ConcurrentDictionary<Guid, CastHandover> _open = new();

    public CastHandover Begin(Guid userId, CastHandoverOrigin current, string targetDeviceId)
    {
        // The session still sits on a TV that never confirmed: go back past it.
        CastHandover? older =
            _open.TryGetValue(userId, out CastHandover? open)
            && DeviceIdentity.Same(open.TargetDeviceId, current.DeviceId)
                ? open
                : null;

        CastHandover newest = new(
            older is null ? current : Merge(older, current),
            targetDeviceId,
            followsUnconfirmed: older is not null
        );
        _open[userId] = newest;
        return newest;
    }

    public void Void(Guid userId) => _open.TryRemove(userId, out _);

    public bool IsNewest(Guid userId, CastHandover handover) =>
        _open.TryGetValue(userId, out CastHandover? open) && ReferenceEquals(open, handover);

    public void Finish(Guid userId, CastHandover handover) =>
        _open.TryRemove(new KeyValuePair<Guid, CastHandover>(userId, handover));

    // The older origin, with whatever the user changed since that hand-off.
    private static CastHandoverOrigin Merge(CastHandover older, CastHandoverOrigin current) =>
        older.Origin with
        {
            TimeMs =
                current.PositionMark == older.HandedPositionMark
                    ? older.Origin.TimeMs
                    : current.TimeMs,
            Volume = current.Volume == older.HandedVolume ? older.Origin.Volume : current.Volume,
        };
}
