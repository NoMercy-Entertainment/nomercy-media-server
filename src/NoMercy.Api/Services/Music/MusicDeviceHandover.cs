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

namespace NoMercy.Api.Services.Music;

/// <summary>Makes another device the active one of a music session; the hub command and a confirmed transfer both use it.</summary>
public sealed class MusicDeviceHandover(
    ConnectedClients clients,
    IClientMessenger messenger,
    MusicPlaybackService playback,
    MusicPlayerStateManager states,
    MusicActiveDeviceRegistry activeDevices,
    ILogger logger
)
{
    public const string HubName = "musicHub";

    /// <summary>Sets the state's device and the active-device registry together.</summary>
    public void Claim(User user, MusicPlayerState state, Device device)
    {
        if (!string.Equals(state.DeviceId, device.DeviceId, StringComparison.Ordinal))
            logger.LogInformation(
                "Active music device changed user={User} from={From} to={To}",
                UserLogText.Of(user),
                state.DeviceId,
                device.DeviceId
            );

        state.DeviceId = device.DeviceId;
        activeDevices.Set(user.Id, device);
    }

    /// <summary>Moves the session to the target and tells every client; without a session only the claim lands.</summary>
    public async Task MoveAsync(User user, Device target, List<Device> devices)
    {
        // A sleeping TV has no live client; its device row still names the new active.
        Device active = clients.OwnedClients(user.Id, target.DeviceId).FirstOrDefault() ?? target;
        bool moved = false;

        // Under the state lock, so the staleness pass never sees the new device with the old heartbeat.
        await playback.WithStateLockAsync(user.Id, async () =>
        {
            if (!states.TryGetValue(user.Id, out MusicPlayerState? state))
            {
                // A local start claims first and plays after: without this the start
                // would resolve to the device that was active last.
                activeDevices.Set(user.Id, active);
                return;
            }

            Claim(user, state, active);
            PrepareForNewDevice(state, target);
            // The target starts playing on this message, so it goes out before the notices below.
            await playback.UpdatePlaybackState(user, state);
            moved = true;
        });

        if (moved)
            await AnnounceAsync(user, target.DeviceId, devices);
    }

    private static void PrepareForNewDevice(MusicPlayerState state, Device target)
    {
        // Volume belongs to the device: the target plays at its own level, not at the source's.
        state.VolumePercentage = MusicVolumeResolver.ResolveTransferVolume(
            state,
            target.DeviceId,
            target.VolumePercent
        );
        state.DeviceVolumes[target.DeviceId] = state.VolumePercentage;

        // The target has proven nothing yet: it gets a fresh heartbeat and the longer
        // first-report window. See MusicPlaybackService.IsActiveDeviceStale.
        state.LastActiveHeartbeatUtc = DateTime.UtcNow;
        state.ActiveDeviceProvenAlive = false;

        // The same position, captured now: the target needs its own drift-free reference point.
        state.SetPosition(state.Time);
    }

    private async Task AnnounceAsync(User user, string deviceId, List<Device> devices)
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

        await messenger.SendTo("ChangeDevice", HubName, user.Id, payload);
        await messenger.SendTo("ConnectedDevicesState", HubName, user.Id, devices);
    }
}
