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
                state.PlayState,
                state.VolumePercentage,
                active
            )
            : new(
                HadSession: false,
                active?.DeviceId,
                TimeMs: 0,
                Playing: false,
                ActiveDevice: active
            );
    }

    // Runs after the hub answered: it may only use injected services, never Context.
    private async Task FinishMusicLaunchAsync(
        Task<CastLaunchOutcome> launch,
        User user,
        Device targetTv,
        string deviceId,
        CastHandoverOrigin origin
    )
    {
        try
        {
            CastLaunchOutcome outcome = await launch;

            // A TV whose app shows up took the hand-off, whatever the launch said.
            if (
                !CastLaunchNotice.IsFailure(outcome)
                || await _castPanelWakeLauncher.WaitForAppStartAsync(() =>
                    _busRegistry.IsAppConnected(targetTv)
                )
            )
                return;

            await ReturnMusicSessionAsync(user, deviceId, origin);

            await CastLaunchNotice.SendAsync(
                _clientMessenger,
                "musicHub",
                user.Id,
                deviceId,
                outcome
            );
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Music cast launch to {DeviceId} did not end", deviceId);
        }
    }

    private async Task ReturnMusicSessionAsync(
        User user,
        string failedDeviceId,
        CastHandoverOrigin origin
    )
    {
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
        state.PlayState = previousStillThere && origin.Playing;
        if (origin.HadSession)
        {
            state.SetPosition(origin.TimeMs);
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
