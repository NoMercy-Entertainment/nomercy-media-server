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

using Microsoft.Extensions.Logging;
using NoMercy.Api.Hubs;
using NoMercy.Api.Hubs.Shared;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Messaging;

namespace NoMercy.Api.Services.Video;

/// <summary>Makes another device the active one of a video session; the hub command and a confirmed transfer both use it.</summary>
public sealed class VideoDeviceHandover(
    IClientMessenger messenger,
    VideoPlaybackService playback,
    VideoPlayerStateManager states,
    ILogger logger
)
{
    /// <summary>True when a session moved; without one the target is only claimed for the next start.</summary>
    public async Task<bool> MoveAsync(User user, Device target)
    {
        if (!states.TryGetValue(user.Id, out VideoPlayerState? state))
        {
            await ClaimWithoutPlaybackAsync(user, target);
            return false;
        }

        logger.LogInformation(
            "Active video device changed user={User} from={From} to={To}",
            UserLogText.Of(user),
            state.DeviceId,
            target.DeviceId
        );
        state.DeviceId = target.DeviceId;

        await messenger.SendTo(
            "ChangeDevice",
            VideoPlaybackService.HubName,
            user.Id,
            BroadcastUnavailableOf(target.DeviceId)
        );
        return true;
    }

    private async Task ClaimWithoutPlaybackAsync(User user, Device target)
    {
        logger.LogInformation(
            "Video device {DeviceId} chosen user={User} without playback: no playback was moved",
            target.DeviceId,
            UserLogText.Of(user)
        );
        VideoPlayerState claimed = VideoPlayerStateFactory.CreateClaimed(
            target.DeviceId,
            target.VolumePercent ?? Device.DefaultVolumePercent
        );
        states.UpdateState(user.Id, claimed);
        await playback.UpdatePlaybackState(user, claimed);
    }

    private static EventPayload<BroadcastEventPayload<VideoEventType>> BroadcastUnavailableOf(
        string deviceId
    ) =>
        new()
        {
            Events =
            [
                new()
                {
                    DeviceBroadcastStatus = new()
                    {
                        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        BroadcastStatus = VideoEventType.BroadcastUnavailable,
                        DeviceId = deviceId,
                    },
                },
            ],
        };
}
