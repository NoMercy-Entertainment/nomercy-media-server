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
using NoMercy.Api.Services.Cast;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Video;

public sealed partial class VideoPlaybackCommands
{
    public async Task<HubCommandResult> ChangeDeviceCommand(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return HubCommandResult.Invalid("Device id is required.");

        User? user = _users.GetUser(_caller.UserId);
        if (user is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        try
        {
            (List<Device> connectedDevices, _) = await _parts.BusRegistry.WithOwnedTvsAsync(
                user.Id,
                Devices()
            );
            if (
                !connectedDevices.Any(device =>
                    device.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase)
                )
            )
                return HubCommandResult.NotFound("Device was not found for this user.");

            return await ChangeDeviceCoreAsync(deviceId, connectedDevices);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not change video device");
            return HubCommandResult.Failed();
        }
    }

    private async Task<HubCommandResult> ChangeDeviceCoreAsync(
        string? deviceId,
        List<Device> connectedDevices
    )
    {
        User? user = _users.GetUser(_caller.UserId);
        if (user is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        if (string.IsNullOrEmpty(deviceId))
        {
            _logger.LogWarning(
                "{Name}: [VideoHub.ChangeDeviceCommand] ignored — deviceId was null/empty",
                user.Name
            );
            return HubCommandResult.Invalid("Device id is required.");
        }

        await SendConnectedDevicesAsync(user, connectedDevices);

        await LaunchReceiverIfNeededAsync(user, deviceId, connectedDevices);

        return await MoveActiveDeviceAsync(user, deviceId, connectedDevices);
    }

    // The list holds the live clients plus the owned TVs, so the picker can hand video to a sleeping TV.
    private Task SendConnectedDevicesAsync(User user, List<Device> connectedDevices) =>
        _parts.ClientMessenger.SendTo(
            "ConnectedDevicesState",
            VideoPlaybackService.HubName,
            user.Id,
            connectedDevices
        );

    // A TV target gets a cast session bundle and a receiver LAUNCH: Cast Connect routes APK-installed
    // TVs to the native app and web-only TVs to cast.nomercy.tv, and both read customData.
    private async Task LaunchReceiverIfNeededAsync(
        User user,
        string deviceId,
        List<Device> connectedDevices
    )
    {
        Device? targetTv = connectedDevices.FirstOrDefault(d =>
            d.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase) && d.Type == "tv"
        );
        string? targetIp = CastAddressOf(targetTv, deviceId);
        bool receiverAlreadyPlays = await ReceiverAlreadyPlaysAsync(
            user,
            deviceId,
            targetTv,
            targetIp
        );

        if (targetTv is not null && targetIp is not null && !receiverAlreadyPlays)
            LaunchReceiver(user, deviceId, targetTv, targetIp);
    }

    // A TV only ever seen from outside this network has no address a Cast LAUNCH could reach,
    // so the panel wake is skipped, never the handoff itself.
    private string? CastAddressOf(Device? targetTv, string deviceId)
    {
        string? targetIp = targetTv switch
        {
            null => null,
            _ => _parts.BusRegistry.ResolveCastAddress(targetTv),
        };

        if (targetTv is not null && targetIp is null)
            _logger.LogWarning(
                "No LAN address recorded for TV {DeviceId} — skipping panel wake",
                deviceId
            );

        return targetIp;
    }

    // A running web receiver swallows a repeat LAUNCH by restarting, which drops the playing item.
    // A hub client can linger after its receiver closed, so the TV itself is asked.
    private async Task<bool> ReceiverAlreadyPlaysAsync(
        User user,
        string deviceId,
        Device? targetTv,
        string? targetIp
    )
    {
        VideoPlayerState? currentState = _parts.StateManager.GetState(user.Id);
        bool receiverRunning =
            targetTv is not null
            && targetIp is not null
            && ReceiverAlreadyPlaysItem(currentState, deviceId, receiverRunning: true)
            && await _parts.WakeLauncher.IsReceiverRunningAsync(targetIp);
        bool receiverAlreadyPlays = ReceiverAlreadyPlaysItem(
            currentState,
            deviceId,
            receiverRunning
        );

        if (receiverAlreadyPlays)
            _logger.LogInformation(
                "Cast launch skipped: {DeviceId} already plays the item user={User}",
                deviceId,
                UserLogText.Of(user)
            );

        return receiverAlreadyPlays;
    }

    // A handoff always wakes the panel, so the target is treated as cold. Not awaited: a Cast
    // launch takes seconds and must not hold up the handoff.
    private void LaunchReceiver(User user, string deviceId, Device targetTv, string targetIp)
    {
        bool targetHasApp = CastAppPresence.HasApp(
            _parts.BusRegistry.AppSeenAt(targetTv.Id),
            DateTime.UtcNow,
            onDeviceBus: _parts.BusRegistry.IsOnline(targetTv.Id)
        );

        _ = _parts
            .WakeLauncher.LaunchIfColdAsync(
                targetIsLive: false,
                targetIp,
                // Not "a hub connection with this device id": the web receiver on a TV without
                // the app connects with the same id, and a Cast Connect launch then drops its video.
                useAndroidReceiver: targetHasApp,
                resolveLaunchData: LaunchDataResolver(user, targetTv),
                isAppOnlineNow: () => _parts.BusRegistry.IsAppConnected(targetTv),
                targetHasApp: targetHasApp
            )
            .ContinueWith(
                task => LogVideoCastLaunch(deviceId, UserLogText.Of(user), OutcomeOf(task)),
                TaskScheduler.Default
            );
    }

    // The handoff values are read now, not when the launch runs.
    private Func<Task<LaunchCustomData?>> LaunchDataResolver(User user, Device targetTv)
    {
        string serverUrl = CastLaunchOrigin.ServerUrl(_parts.NetworkDiscovery);
        string locale = CastLaunchOrigin.SenderLocale(_caller.AcceptLanguage);
        CastIntent intent = ResolveVideoIntent(user.Id);
        string? callerBearer = _caller.Bearer;

        return () =>
            _parts.CastTokens.MintForTvAsync(
                callerBearer,
                user.Id,
                serverUrl,
                intent,
                locale,
                targetTv
            );
    }

    private static CastLaunchOutcome OutcomeOf(Task<CastLaunchOutcome> task) =>
        task.IsCompletedSuccessfully switch
        {
            true => task.Result,
            false => CastLaunchOutcome.Failed,
        };

    private async Task<HubCommandResult> MoveActiveDeviceAsync(
        User user,
        string deviceId,
        List<Device> connectedDevices
    )
    {
        if (!_parts.StateManager.TryGetValue(user.Id, out VideoPlayerState? playerState))
            return await ClaimWithoutPlaybackAsync(user, deviceId, connectedDevices);

        _logger.LogInformation(
            "Active video device changed user={User} from={From} to={To}",
            UserLogText.Of(user),
            playerState.DeviceId,
            deviceId
        );
        playerState.DeviceId = deviceId;

        await _parts.ClientMessenger.SendTo(
            "ChangeDevice",
            VideoPlaybackService.HubName,
            user.Id,
            BroadcastUnavailableOf(deviceId)
        );

        return HubCommandResult.Success();
    }

    private async Task<HubCommandResult> ClaimWithoutPlaybackAsync(
        User user,
        string deviceId,
        List<Device> connectedDevices
    )
    {
        _logger.LogInformation(
            "Video device {DeviceId} chosen user={User} without playback: no playback was moved",
            deviceId,
            UserLogText.Of(user)
        );
        VideoPlayerState claimed = VideoPlayerStateFactory.CreateClaimed(
            deviceId,
            connectedDevices
                .FirstOrDefault(d =>
                    d.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase)
                )
                ?.VolumePercent
                ?? Device.DefaultVolumePercent
        );
        _parts.StateManager.UpdateState(user.Id, claimed);
        await _parts.PlaybackService.UpdatePlaybackState(user, claimed);
        return HubCommandResult.NoPlaybackMoved();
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

    internal static bool ReceiverAlreadyPlaysItem(
        VideoPlayerState? state,
        string deviceId,
        bool receiverRunning
    ) =>
        receiverRunning
        && state?.CurrentItem is not null
        && state.PlayState
        && string.Equals(state.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase);

    private void LogVideoCastLaunch(string deviceId, string user, CastLaunchOutcome outcome)
    {
        _logger.Log(
            outcome switch
            {
                CastLaunchOutcome.Launched => LogLevel.Information,
                CastLaunchOutcome.Failed => LogLevel.Error,
                _ => LogLevel.Warning,
            },
            "Video cast launch to {DeviceId} user={User}: {Outcome}",
            deviceId,
            user,
            outcome
        );
    }
}
