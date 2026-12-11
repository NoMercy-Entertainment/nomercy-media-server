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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NoMercy.Api.Services.Cast;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Activity;
using NoMercy.Database.Models.Users;
using NoMercy.Encoder.Devices;
using NoMercy.Networking;
using NoMercy.Networking.Devices;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Hubs;

[Authorize]
public sealed class DeviceHub : ConnectionHub
{
    private readonly IDeviceStateRepository _deviceStateRepository;
    private readonly DeviceBusRegistry _busRegistry;
    private readonly IDeviceCapabilityRegistry _capabilityRegistry;
    private readonly ICastMdnsRegistry _castMdnsRegistry;
    private readonly ILogger<DeviceHub> _logger;
    private readonly IServerCastWaker _castWaker;

    public DeviceHub(
        IHttpContextAccessor httpContextAccessor,
        IDbContextFactory<MediaContext> contextFactory,
        ConnectedClients connectedClients,
        DeviceBusRegistry busRegistry,
        IDeviceStateRepository deviceStateRepository,
        IActivityLogger activityLogger,
        IDeviceCapabilityRegistry capabilityRegistry,
        ICastMdnsRegistry castMdnsRegistry,
        IServerCastWaker castWaker,
        ILogger<DeviceHub> logger
    )
        : base(httpContextAccessor, contextFactory, connectedClients, activityLogger)
    {
        _deviceStateRepository = deviceStateRepository;
        _busRegistry = busRegistry;
        _capabilityRegistry = capabilityRegistry;
        _castMdnsRegistry = castMdnsRegistry;
        _castWaker = castWaker;
        _logger = logger;
    }

    private string? ResolveDeviceIdFromContext()
    {
        if (!ConnectedClients.Clients.TryGetValue(Context.ConnectionId, out Client? client))
            return null;
        return string.IsNullOrEmpty(client.DeviceId) switch
        {
            true => null,
            false => client.DeviceId,
        };
    }

    public async Task<HubCommandResult> DeclareCapabilities(DeviceCapabilities payload)
    {
        if (
            payload is null
            || payload.AudioCodecs is null
            || payload.VideoCodecs is null
            || payload.AudioCodecs.Any(string.IsNullOrWhiteSpace)
            || payload.VideoCodecs.Any(string.IsNullOrWhiteSpace)
            || payload.MaxAudioChannels is < 1 or > 32
            || payload.MaxVideoHeight is < 1
            || payload.PlayerBufferCapMb is < 1
            || !Enum.IsDefined(payload.RamTier)
            || !Enum.IsDefined(payload.DolbyVision)
        )
            return HubCommandResult.Invalid("Device capabilities are invalid.");

        string? deviceId = ResolveDeviceIdFromContext();
        if (deviceId is null)
            return HubCommandResult.NotFound("Connected device was not found.");

        try
        {
            if (
                !await _deviceStateRepository.SetCapabilitiesAsync(
                    deviceId,
                    JsonConvert.SerializeObject(payload)
                )
            )
                return HubCommandResult.NotFound("Device was not found.");

            _capabilityRegistry.Set(deviceId, payload);

            _logger.LogInformation(
                "Device {DeviceId} declared capabilities: channels={Channels} codecs=[{Codecs}] ramTier={Tier}",
                [
                    deviceId,
                    payload.MaxAudioChannels,
                    string.Join(",", payload.AudioCodecs),
                    payload.RamTier,
                ]
            );
            return HubCommandResult.Success();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Could not declare capabilities for device {DeviceId}",
                deviceId
            );
            return HubCommandResult.Failed();
        }
    }

    public async Task<List<DeviceListItem>> GetDevices()
    {
        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return [];

        List<Device> rows = await _deviceStateRepository.GetListedDevicesAsync(user.Id);

        return DeviceListComposer.Compose(
            rows,
            _busRegistry.IsOnline,
            _busRegistry.GetStatus,
            _castMdnsRegistry,
            _busRegistry.IsOnMusicHub
        );
    }

    public Task<HubCommandResult> WakeForMusic(string deviceId) =>
        WakeSafelyAsync(deviceId, "wake_for_music");

    public Task<HubCommandResult> WakeForVideo(string deviceId) =>
        WakeSafelyAsync(deviceId, "wake_for_video");

    private async Task<HubCommandResult> WakeSafelyAsync(string deviceId, string wakeType)
    {
        if (!Ulid.TryParse(deviceId, out Ulid id) || id == Ulid.Empty)
            return HubCommandResult.FromWakeStatus("invalid_input");

        try
        {
            return await WakeAsync(deviceId, wakeType);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not wake device {DeviceId}", deviceId);
            return HubCommandResult.FromWakeStatus("operation_failed");
        }
    }

    private async Task<HubCommandResult> WakeAsync(string deviceId, string wakeType)
    {
        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return HubCommandResult.FromWakeStatus("not_owned");

        if (!Ulid.TryParse(deviceId, out Ulid id))
            return HubCommandResult.FromWakeStatus("invalid_input");

        Device? device = await _deviceStateRepository.GetOwnedAsync(id, user.Id);
        if (device is null)
            return HubCommandResult.FromWakeStatus("not_owned");

        if (_busRegistry.IsOnline(device.Id))
        {
            bool sent = await _busRegistry.SendAsync(
                device.Id,
                new { type = wakeType, session_id = Guid.NewGuid().ToString() }
            );
            _logger.Log(
                sent switch
                {
                    true => LogLevel.Information,
                    false => LogLevel.Warning,
                },
                "Wake {WakeType} device={DeviceId} via device bus: {Result}",
                wakeType,
                deviceId,
                sent switch
                {
                    true => "frame sent",
                    false => "no route, frame not sent",
                }
            );
            return HubCommandResult.FromWakeStatus(
                sent switch
                {
                    true => "wake_sent",
                    false => "no_route",
                }
            );
        }

        _logger.LogInformation(
            "Wake {WakeType} device={DeviceId} is off the device bus, requesting a server-side Cast launch",
            wakeType,
            deviceId
        );

        // Off the bus: the server does the Cast wake itself rather than handing the
        // job back to whichever client happened to ask. `cast_fallback` made the
        // feature only as reliable as the weakest sender on the network — and left
        // any client without a Cast SDK unable to wake a TV at all.
        bool dispatched = await _castWaker.WakeAsync(
            device,
            user.Id,
            CastIntent.Idle(),
            CallerBearer.From(Context)
        );
        return HubCommandResult.FromWakeStatus(
            dispatched switch
            {
                true => "wake_sent",
                false => "no_route",
            }
        );
    }

    // Statuses: cast_sent, invalid_input, not_owned, forbidden, not_found, no_route.
    public async Task<HubCommandResult> CastToNearby(string deviceId, NearbyCastRequest request)
    {
        bool hasMusic =
            request is not null
            && !string.IsNullOrWhiteSpace(request.ListType)
            && !string.IsNullOrWhiteSpace(request.ListId);
        bool hasVideo =
            request is not null
            && !string.IsNullOrWhiteSpace(request.MediaType)
            && !string.IsNullOrWhiteSpace(request.MediaId);
        if (
            !Ulid.TryParse(deviceId, out Ulid id)
            || id == Ulid.Empty
            || request is null
            || (!hasMusic && !hasVideo)
        )
            return HubCommandResult.FromWakeStatus("invalid_input");

        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return HubCommandResult.FromWakeStatus("not_owned");
        if (!user.Allowed && !user.Owner)
            return HubCommandResult.Forbidden("Caller has no media access.");

        CastMdnsHit? hit = _castMdnsRegistry
            .GetSeen()
            .FirstOrDefault(h => DeviceListComposer.DeterministicId(h.Id) == id);
        if (hit is null)
            return HubCommandResult.NotFound("Nearby device was not found.");

        try
        {
            // Never persisted: the row only carries the address and name to the launcher.
            Device nearby = new()
            {
                Id = id,
                Name = hit.FriendlyName ?? hit.Model ?? "Chromecast device",
                LanIp = hit.Ip,
                Type = "chromecast",
            };
            CastIntent intent = hasMusic switch
            {
                true => CastIntent.PlayMusic(
                    request.ListType!,
                    request.ListId!,
                    request.TrackId,
                    request.ResumeAt
                ),
                false => CastIntent.PlayVideo(
                    request.MediaType!,
                    request.MediaId!,
                    request.ResumeAt,
                    request.AudioLanguage,
                    request.SubtitleLanguage,
                    request.SubtitleType,
                    request.SubtitleCodec,
                    request.Season,
                    request.Episode
                ),
            };

            // Web Receiver: the NoMercy app may not be installed on a TV we never registered.
            bool dispatched = await _castWaker.WakeAsync(
                nearby,
                user.Id,
                intent,
                CallerBearer.From(Context),
                useAndroidReceiver: false
            );
            return dispatched switch
            {
                true => new HubCommandResult(true, null, null, "cast_sent"),
                false => HubCommandResult.FromWakeStatus("no_route"),
            };
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not cast to nearby device {DeviceId}", deviceId);
            return HubCommandResult.Failed();
        }
    }

    public async Task<List<DeviceDropNoticeDto>> PendingNotices()
    {
        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return [];

        List<DeviceDropNotice> notices = await _deviceStateRepository.TakePendingDropNoticesAsync(
            user.Id
        );

        return [.. notices.Select(n => new DeviceDropNoticeDto(n.DeviceName, n.Reason))];
    }

    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();

        User? user = UserCacheService.GetUser(Context.User.UserId());
        if (user is null)
            return;

        // Wait briefly so the client's 'DeviceListChanged' handler is registered
        // before the broadcast lands. Mirrors the same fix on MusicHub — without
        // this delay the SignalR Java client drops the initial push because the
        // handler registration happens after the connection's Started callback.
        try
        {
            await Task.Delay(500, Context.ConnectionAborted);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        List<DeviceListItem> list = await GetDevices();

        // Broadcast to the WHOLE user group, not just the connecting client.
        // Clients.Caller only refreshed the newly-connected device's own picker;
        // every other already-connected device (e.g. a second TV, a phone) never
        // learned about the new device until it happened to reconnect itself.
        await Clients.User(user.Id.ToString()).SendAsync("DeviceListChanged", list);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        User? user = UserCacheService.GetUser(Context.User.UserId());

        await base.OnDisconnectedAsync(exception);

        if (user is null)
            return;

        List<DeviceListItem> list = await GetDevices();
        await Clients.User(user.Id.ToString()).SendAsync("DeviceListChanged", list);
    }
}
