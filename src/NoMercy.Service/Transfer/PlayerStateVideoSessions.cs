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

using System.Globalization;
using NoMercy.Api.Services.Video;
using NoMercy.Realtime.Transfer.Video;

namespace NoMercy.Service.Transfer;

/// <summary>The video session of an account, kept in the video hub's player state.</summary>
internal sealed class PlayerStateVideoSessions(
    VideoPlayerStateManager states,
    VideoDeviceHandover handover,
    TransferTargets targets
) : IVideoSessions
{
    private const double MillisecondsPerSecond = 1000.0;

    public VideoSession? ActiveOn(Guid ownerId, string deviceId)
    {
        if (!states.TryGetValue(ownerId, out VideoPlayerState? state) || state.DeviceId != deviceId)
            return null;
        if (state.CurrentItem is not { } current)
            return null;

        VideoItem item = new(
            current.VideoType,
            current.TmdbId.ToString(CultureInfo.InvariantCulture),
            current.Season,
            current.Episode
        );
        return new(item, state.Time / MillisecondsPerSecond);
    }

    public async Task MoveTo(Guid ownerId, string deviceId)
    {
        if (await targets.Find(ownerId, deviceId, VideoPlaybackService.HubName) is { } target)
            await handover.MoveAsync(target.User, target.Device);
    }

    // An account has one session and MoveTo renames its device: ending it on the source would end what moves.
    public void StopOn(Guid ownerId, string deviceId) { }
}
