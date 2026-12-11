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

using NoMercy.Api.DTOs.Music;
using NoMercy.Api.Services.Music;
using NoMercy.Realtime.Transfer.Music;

namespace NoMercy.Service.Transfer;

/// <summary>The music session of an account, read from the music hub's player state.</summary>
internal sealed class PlayerStateMusicSessions(MusicPlayerStateManager states) : IMusicSessions
{
    private const double MillisecondsPerSecond = 1000.0;

    public MusicSession? ActiveOn(Guid ownerId, string deviceId)
    {
        if (!states.TryGetValue(ownerId, out MusicPlayerState? state) || state.DeviceId != deviceId)
            return null;
        if (state.CurrentItem is not { } current)
            return null;

        List<MusicTrack> queue =
        [
            .. state.Backlog.Select(Track),
            Track(current),
            .. state.Playlist.Select(Track),
        ];
        return new(queue, state.Backlog.Count, state.Time / MillisecondsPerSecond);
    }

    // The devices move the player state themselves over the music hub when they start or stop;
    // writing it here as well would change the music transfer path that works today.
    public void MoveTo(Guid ownerId, string deviceId) { }

    public void StopOn(Guid ownerId, string deviceId) { }

    private static MusicTrack Track(PlaylistTrackDto track) =>
        new(track.Id.ToString(), track.Name, track.Path, track.Cover);
}
