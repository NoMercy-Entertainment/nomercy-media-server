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
using NoMercy.Api.Services.Music;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Hubs;

public partial class MusicHub
{
    private CastHandoverOrigin CaptureMusicOrigin(Guid userId)
    {
        _activeDeviceRegistry.TryGet(userId, out Device? active);
        return _musicPlayerStateManager.TryGetValue(userId, out MusicPlayerState? state)
            ? new(
                HadSession: true,
                state.DeviceId,
                state.Time,
                state.PositionCapturedAtMs,
                state.VolumePercentage,
                active
            )
            : new(HadSession: false, active?.DeviceId, ActiveDevice: active);
    }

    // Runs after the hub answered: it may only use injected services, never Context.
    private async Task FinishMusicLaunchAsync(
        Task<CastLaunchOutcome> launch,
        User user,
        Device targetTv,
        string deviceId,
        CastHandover handover
    )
    {
        CastHandoverTracker handOvers = _musicPlayerStateManager.HandOvers;
        try
        {
            CastLaunchOutcome outcome = await launch;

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

            await ReturnMusicSessionAsync(user, deviceId, handover);

            await CastLaunchNotice.SendAsync(
                _clientMessenger,
                "musicHub",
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
            _logger.LogError(exception, "Music cast launch to {DeviceId} did not end", deviceId);
        }
        finally
        {
            handOvers.Finish(user.Id, handover);
        }
    }

    private async Task ReturnMusicSessionAsync(
        User user,
        string failedDeviceId,
        CastHandover handover
    )
    {
        CastHandoverOrigin origin = handover.Origin;
        if (string.Equals(origin.DeviceId, failedDeviceId, StringComparison.OrdinalIgnoreCase))
            return;

        if (!_musicPlayerStateManager.TryGetValue(user.Id, out MusicPlayerState? state))
        {
            RestoreActiveDevice(user.Id, failedDeviceId, origin.ActiveDevice);
            return;
        }

        if (!string.Equals(state.DeviceId, failedDeviceId, StringComparison.OrdinalIgnoreCase))
            return;

        bool previousStillThere =
            origin.DeviceId is not null && OwnedClients(user.Id, origin.DeviceId).Any();
        state.DeviceId = previousStillThere ? origin.DeviceId : null;
        // Playing or paused is what the user left it at, unless nothing can play it.
        state.PlayState = previousStillThere && state.PlayState;
        if (origin.HadSession)
        {
            state.SetPosition(
                state.PositionCapturedAtMs == handover.HandedPositionMark
                    ? origin.TimeMs
                    : state.Time
            );
            if (state.VolumePercentage == handover.HandedVolume)
                state.VolumePercentage = origin.Volume;
        }

        state.LastActiveHeartbeatUtc = DateTime.UtcNow;
        state.ActiveDeviceProvenAlive = false;
        RestoreActiveDevice(
            user.Id,
            failedDeviceId,
            previousStillThere ? origin.ActiveDevice : null
        );

        _logger.LogInformation(
            "Music session back from {From} to {To} user={User}: the TV could not be launched",
            failedDeviceId,
            state.DeviceId,
            UserLogText.Of(user)
        );
        await _musicPlaybackService.UpdatePlaybackState(user, state);
        if (state.DeviceId is not null)
            await SendMusicDeviceChangeAsync(user.Id, state.DeviceId);
    }

    private void RestoreActiveDevice(Guid userId, string failedDeviceId, Device? previous)
    {
        if (!_activeDeviceRegistry.RemoveIfMatches(userId, failedDeviceId))
            return;

        if (previous is not null)
            _activeDeviceRegistry.Set(userId, previous);
    }

    private Task SendMusicDeviceChangeAsync(Guid userId, string deviceId)
    {
        EventPayload<BroadcastEventPayload<MusicEventType>> payload = new()
        {
            Events =
            [
                new()
                {
                    DeviceBroadcastStatus = new()
                    {
                        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        BroadcastStatus = MusicEventType.BroadcastUnavailable,
                        DeviceId = deviceId,
                    },
                },
            ],
        };

        return _clientMessenger.SendTo("ChangeDevice", "musicHub", userId, payload);
    }
}
