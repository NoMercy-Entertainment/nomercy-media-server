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
using NoMercy.Api.Hubs.Shared;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Hubs;

public partial class VideoHub
{
    private CastHandoverOrigin CaptureVideoOrigin(Guid userId)
    {
        VideoPlayerState? state = _videoPlayerStateManager.GetState(userId);
        return state is null
            ? new(HadSession: false, DeviceId: null)
            : new(HadSession: true, state.DeviceId);
    }

    // Runs after the hub answered: it may only use injected services, never Context.
    private async Task FinishVideoLaunchAsync(
        Task<CastLaunchOutcome> launch,
        User user,
        Device targetTv,
        string deviceId,
        CastHandover handover
    )
    {
        CastHandoverTracker handOvers = _videoPlayerStateManager.HandOvers;
        try
        {
            CastLaunchOutcome outcome = await launch;
            LogVideoCastLaunch(deviceId, UserLogText.Of(user), outcome);

            // A skipped launch behind an unconfirmed one proves nothing about the TV.
            bool mayHaveFailed =
                CastLaunchNotice.IsFailure(outcome)
                || (handover.FollowsUnconfirmed && outcome == CastLaunchOutcome.SkippedRecent);

            // A TV whose app shows up took the hand-off, whatever the launch said.
            bool stands =
                !mayHaveFailed
                || await _castPanelWakeLauncher.WaitForAppStartAsync(() =>
                    !handOvers.IsNewest(user.Id, handover)
                    || _busRegistry.IsAppConnectedFor(targetTv, user.Id)
                );
            if (stands || !handOvers.IsNewest(user.Id, handover))
                return;

            await ReturnVideoSessionAsync(user, deviceId, handover.Origin);

            await CastLaunchNotice.SendAsync(
                _clientMessenger,
                "videoHub",
                user.Id,
                deviceId,
                // A launch skipped as a repeat still ends here as a TV that never started.
                outcome == CastLaunchOutcome.SkippedRecent
                    ? CastLaunchOutcome.Failed
                    : outcome
            );
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Video cast launch to {DeviceId} did not end", deviceId);
        }
        finally
        {
            handOvers.Finish(user.Id, handover);
        }
    }

    private async Task ReturnVideoSessionAsync(
        User user,
        string failedDeviceId,
        CastHandoverOrigin origin
    )
    {
        if (
            !_videoPlayerStateManager.TryGetValue(user.Id, out VideoPlayerState? state)
            || !string.Equals(state.DeviceId, failedDeviceId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(origin.DeviceId, failedDeviceId, StringComparison.OrdinalIgnoreCase)
        )
            return;

        // The pick alone made this session: nothing is left to keep.
        if (!origin.HadSession && state.CurrentItem is null)
        {
            _videoPlayerStateManager.RemoveState(user.Id);
            await _videoPlaybackService.UpdatePlaybackState(user, null);
            return;
        }

        bool previousStillThere = ConnectedClients.Clients.Values.Any(client =>
            client.Sub == user.Id
            && client.DeviceId.Equals(origin.DeviceId, StringComparison.OrdinalIgnoreCase)
        );
        state.DeviceId = previousStillThere ? origin.DeviceId : null;
        // Position and play state are the user's: the hand-off never changed them.
        state.PlayState = previousStillThere && state.PlayState;

        _logger.LogInformation(
            "Video session back from {From} to {To} user={User}: the TV could not be launched",
            failedDeviceId,
            state.DeviceId,
            UserLogText.Of(user)
        );
        await _videoPlaybackService.UpdatePlaybackState(user, state);
        if (state.DeviceId is not null)
            await SendVideoDeviceChangeAsync(user.Id, state.DeviceId);
    }

    private Task SendVideoDeviceChangeAsync(Guid userId, string deviceId)
    {
        EventPayload<BroadcastEventPayload<VideoEventType>> payload = new()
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

        return _clientMessenger.SendTo("ChangeDevice", "videoHub", userId, payload);
    }
}
