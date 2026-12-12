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
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using NoMercy.Api.Hubs;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Devices;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Messaging;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Api.WebSockets;

public sealed class DeviceBusRegistry(
    IDeviceStateRepository deviceStateRepository,
    IHubContext<DeviceHub> hubContext,
    ICastMdnsRegistry castMdnsRegistry,
    ConnectedClients? connectedClients = null,
    IConfigurationStore? configurationStore = null
) : IDeviceListChangeNotifier, IOwnedTvRoster
{
    private const string AppSeenKeyPrefix = "cast_app_seen:";

    private readonly ConcurrentDictionary<Ulid, WebSocket> _live = new();

    // Only the app joins the bus, so this is the one record of "this TV has the app"; kept in the
    // settings store so a TV asleep since the last restart still counts.
    public void NoteAppSeen(Ulid deviceId) =>
        configurationStore?.SetValue(
            AppSeenKeyPrefix + deviceId,
            DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
        );

    public DateTime? AppSeenAt(Ulid deviceId) =>
        DateTime.TryParse(
            configurationStore?.GetValue(AppSeenKeyPrefix + deviceId),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out DateTime seenAt
        ) switch
        {
            true => seenAt,
            false => null,
        };

    // Per-device foreground/screen state reported by the device-bus client.
    // Phone-side picker reads these via DeviceListItem to decide whether to
    // fire the Cast SDK CEC wake (skip when both are true — panel is on with
    // our app already on screen, no wake needed).
    private readonly ConcurrentDictionary<Ulid, (bool Foreground, bool ScreenOn)> _status = new();

    public void UpdateStatus(Ulid deviceId, bool foreground, bool screenOn)
    {
        _status[deviceId] = (foreground, screenOn);
    }

    // A live entry can carry only the public address it connected from; the stored row keeps the LAN one.
    private readonly ConcurrentDictionary<string, string> _storedCastAddress = new(
        StringComparer.OrdinalIgnoreCase
    );

    public string? ResolveCastAddress(Device tv) =>
        CastAddress.ResolveForDevice(
            tv,
            castMdnsRegistry.GetSeen(),
            castMdnsRegistry.GetLastKnown()
        ) ?? _storedCastAddress.GetValueOrDefault(tv.DeviceId);

    public (bool Foreground, bool ScreenOn) GetStatus(Ulid deviceId) =>
        _status.TryGetValue(deviceId, out (bool Foreground, bool ScreenOn) s) switch
        {
            true => s,
            false => (false, false),
        };

    private readonly ConcurrentDictionary<Ulid, string> _sessions = new();

    public string? GetSessionId(Ulid deviceId) =>
        _sessions.TryGetValue(deviceId, out string? sid) switch
        {
            true => sid,
            false => null,
        };

    public async Task Register(Ulid deviceId, WebSocket ws, string? sessionId = null)
    {
        _live[deviceId] = ws;
        NoteHeard(deviceId);
        NoteAppSeen(deviceId);
        if (sessionId is not null)
            _sessions[deviceId] = sessionId;
        else
            _sessions.TryRemove(deviceId, out _);

        if (await deviceStateRepository.GetOwnerAsync(deviceId) is { } owner)
            await BroadcastChange(owner);
    }

    public async Task Unregister(Ulid deviceId, WebSocket ws)
    {
        if (!_live.TryRemove(new KeyValuePair<Ulid, WebSocket>(deviceId, ws)))
            return;

        _status.TryRemove(deviceId, out _);
        _lastHeard.TryRemove(deviceId, out _);
        _sendGates.TryRemove(deviceId, out _);

        Guid? owner =await deviceStateRepository.GetOwnerAsync(deviceId);

        // WsConnectedAt is not "is the device-bus socket open right now" — it's
        // DeviceDropRuleCronJob's and DeviceListComposer's only record of when
        // this device was last known alive at all, across every connection
        // type (ConnectionHub.OnConnectedAsync writes it from every hub, not
        // just this one). Nulling it here on an ordinary, expected disconnect
        // wiped that history every time the device-bus socket dropped — which
        // it does often and normally — even while the device stayed live and
        // in active use over MusicHub. That falsely read as "never seen" to
        // the drop rule and as a blank "last seen" to the device list.
        // Confirmed live, real TV, 2026-09-09: "Tv in woonkamer" was disowned
        // as abandoned, repeatedly, hours apart, while under continuous real
        // MusicHub control the whole time.

        if (owner is not null)
            await BroadcastChange(owner.Value);
    }

    public bool IsOnline(Ulid deviceId) =>
        _live.TryGetValue(deviceId, out WebSocket? ws) && ws.State == WebSocketState.Open;

    // The app connects its hubs before (or without) its device-bus link.
    public bool IsAppConnected(Device device) =>
        IsOnline(device.Id)
        || (
            connectedClients?.Clients.Values.Any(c =>
                c.DeviceId.Equals(device.DeviceId, StringComparison.OrdinalIgnoreCase)
            )
            ?? false
        );

    // The web receiver never joins the device bus; it is reachable on MusicHub.
    public bool IsOnMusicHub(Device device) =>
        connectedClients is not null
        && DeviceBusEndpoint.IsStillOnMusicHub(connectedClients, device.DeviceId);

    public async Task<bool> SendAsync(
        Ulid deviceId,
        object payload,
        CancellationToken ct = default,
        TimeSpan? sendTimeout = null
    )
    {
        if (!_live.TryGetValue(deviceId, out WebSocket? ws) || ws.State != WebSocketState.Open)
            return false;

        string json = JsonSerializer.Serialize(payload);
        byte[] bytes = Encoding.UTF8.GetBytes(json);

        // A WebSocket allows one send at a time, and a half-open socket never finishes one.
        SemaphoreSlim gate = _sendGates.GetOrAdd(deviceId, _ => new SemaphoreSlim(1, 1));
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(sendTimeout ?? SendTimeout);
        try
        {
            await gate.WaitAsync(timeout.Token);
            try
            {
                await ws.SendAsync(bytes, WebSocketMessageType.Text, true, timeout.Token);
            }
            finally
            {
                gate.Release();
            }
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await EvictAsync(deviceId, ws);
            return false;
        }
        catch (WebSocketException)
        {
            await EvictAsync(deviceId, ws);
            return false;
        }
    }

    /// <summary>How long one send may take before the socket counts as half open.</summary>
    public static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How often the server pings every device on the bus.</summary>
    public static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(30);

    /// <summary>A socket that sent nothing for this long is evicted (two missed ping rounds).</summary>
    public static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(75);

    private readonly ConcurrentDictionary<Ulid, SemaphoreSlim> _sendGates = new();
    private readonly ConcurrentDictionary<Ulid, DateTime> _lastHeard = new();

    /// <summary>Records that the device sent something; any frame proves the socket is alive.</summary>
    public void NoteHeard(Ulid deviceId) => _lastHeard[deviceId] = DateTime.UtcNow;

    /// <summary>Aborts a dead socket and removes it, so the pickers stop offering the TV.</summary>
    public async Task EvictAsync(Ulid deviceId, WebSocket ws)
    {
        ws.Abort();
        await Unregister(deviceId, ws);
    }

    /// <summary>One ping round: evicts sockets silent past the limit, pings the rest.</summary>
    public async Task<int> PingAndEvictAsync(DateTime nowUtc, CancellationToken ct)
    {
        int evicted = 0;
        foreach ((Ulid deviceId, WebSocket ws) in _live.ToArray())
        {
            DateTime heard = _lastHeard.GetValueOrDefault(deviceId, DateTime.MinValue);
            if (ws.State != WebSocketState.Open || nowUtc - heard > SilenceLimit)
            {
                await EvictAsync(deviceId, ws);
                evicted++;
                continue;
            }

            await SendAsync(deviceId, new { type = "ping" }, ct);
        }
        return evicted;
    }

    public const int RevokedCloseCode = 4403;
    public const string RevokedCloseReason = "device_forgotten";

    public static async Task CloseRevokedAsync(WebSocket ws)
    {
        if (ws.State != WebSocketState.Open)
            return;

        try
        {
            byte[] frame = Encoding.UTF8.GetBytes("{\"type\":\"revoked\"}");
            await ws.SendAsync(frame, WebSocketMessageType.Text, true, CancellationToken.None);
            await ws.CloseAsync(
                (WebSocketCloseStatus)RevokedCloseCode,
                RevokedCloseReason,
                CancellationToken.None
            );
        }
        catch (WebSocketException)
        {
            ws.Abort();
        }
    }

    public async Task ForceCloseRevokedAsync(Ulid deviceId)
    {
        if (!_live.TryRemove(deviceId, out WebSocket? ws))
            return;

        _status.TryRemove(deviceId, out _);
        _sessions.TryRemove(deviceId, out _);
        await CloseRevokedAsync(ws);
    }

    public void ForceClose(Ulid deviceId)
    {
        if (!_live.TryRemove(deviceId, out WebSocket? ws))
            return;

        _status.TryRemove(deviceId, out _);
        if (ws.State == WebSocketState.Open)
            ws.Abort();
    }

    /// <summary>
    /// The hub's connected devices plus every TV the user owns that is not among them, so
    /// a picker can hand playback to a sleeping TV. Also returns the owned TVs themselves.
    /// </summary>
    public async Task<(List<Device> Devices, List<Device> OwnedTvs)> WithOwnedTvsAsync(
        Guid ownerUserId,
        List<Device> connected
    )
    {
        List<Device> ownedTvs = await deviceStateRepository.GetOwnedTvsAsync(ownerUserId);
        foreach (Device tv in ownedTvs)
        {
            string? stored = CastAddress.Resolve(tv.LanIp, tv.Ip);
            if (stored is not null)
                _storedCastAddress[tv.DeviceId] = stored;
        }

        HashSet<string> seenDeviceIds = new(
            connected.Select(device => device.DeviceId),
            StringComparer.OrdinalIgnoreCase
        );

        return ([.. connected, .. ownedTvs.Where(tv => seenDeviceIds.Add(tv.DeviceId))], ownedTvs);
    }

    public async Task BroadcastChange(Guid ownerUserId)
    {
        List<Device> rows = await deviceStateRepository.GetListedDevicesAsync(ownerUserId);

        List<DeviceListItem> items = DeviceListComposer.Compose(
            rows,
            IsOnline,
            GetStatus,
            castMdnsRegistry,
            IsOnMusicHub
        );

        await hubContext.Clients.User(ownerUserId.ToString()).SendAsync("DeviceListChanged", items);

        if (AfterListChange is { } tell)
            await tell(ownerUserId);
    }

    /// <summary>Told after each list broadcast, so /realtime sends its own event beside the old one. Set once at start.</summary>
    public Func<Guid, Task>? AfterListChange { get; set; }
}
