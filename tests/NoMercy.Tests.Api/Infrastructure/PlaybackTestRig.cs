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

using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Music;
using NoMercy.Data.Activity;
using NoMercy.Database;
using NoMercy.Events;
using NoMercy.Networking.Http;
using NoMercy.Realtime.Playback;

namespace NoMercy.Tests.Api.Infrastructure;

/// <summary>What the video and music playback tests share: a registered device, a /realtime call and a count of the activity rows a play writes.</summary>
public sealed class PlaybackTestRig(NoMercyApiFactory factory)
{
    public Guid UserId { get; } = TestAuthHandler.DefaultUserId;

    public Task<PlaybackResult> Run(
        PlaybackKind kind,
        string? deviceId,
        string method,
        JToken? payload
    ) => RunOn(kind, deviceId, Guid.NewGuid().ToString(), method, payload);

    public Task<PlaybackResult> RunOn(
        PlaybackKind kind,
        string? deviceId,
        string connectionId,
        string method,
        JToken? payload
    ) =>
        factory
            .Services.GetRequiredService<IPlaybackCommands>()
            .Run(kind, new(UserId, deviceId, connectionId, method, payload));

    /// <summary>Stores a device row of this user, as a device.hello on /realtime does.</summary>
    public async Task<string> StoreDevice()
    {
        string deviceId = $"kmp-{Guid.NewGuid()}";
        await using MediaContext context = await factory
            .Services.GetRequiredService<IDbContextFactory<MediaContext>>()
            .CreateDbContextAsync();
        context.Devices.Add(
            new()
            {
                DeviceId = deviceId,
                Type = "phone",
                Name = deviceId,
                OwnerUserId = UserId,
            }
        );
        await context.SaveChangesAsync();
        return deviceId;
    }

    public void CloseRealtime(string connectionId) =>
        factory.GetConnectedClients().Clients.TryRemove(connectionId, out _);

    public IDisposable RecordActivity(List<ActivityRecordedEvent> rows) =>
        factory
            .Services.GetRequiredService<IEventBus>()
            .Subscribe<ActivityRecordedEvent>(
                (row, _) =>
                {
                    rows.Add(row);
                    return Task.CompletedTask;
                }
            );

    public bool IsStartedBy(ActivityRecordedEvent row, Client device) =>
        row.Type == "playback.started" && row.UserId == UserId && row.DeviceId == device.Id;

    public Client Register(string endpoint, string deviceId)
    {
        Client client = new()
        {
            Id = Ulid.NewUlid(),
            Sub = UserId,
            DeviceId = deviceId,
            Endpoint = endpoint,
            Type = "web",
            Socket = Mock.Of<ISingleClientProxy>(),
        };
        factory.GetConnectedClients().Clients[Guid.NewGuid().ToString()] = client;
        return client;
    }

    public string ConnectionOf(Client client) =>
        factory.GetConnectedClients().Clients.First(pair => pair.Value == client).Key;

    public void Unregister(Client client) =>
        factory.GetConnectedClients().Clients.TryRemove(ConnectionOf(client), out _);

    public HubCallerContext CallerContext(string connectionId)
    {
        Mock<HubCallerContext> context = new();
        context
            .Setup(c => c.User)
            .Returns(
                new ClaimsPrincipal(
                    new ClaimsIdentity([new(ClaimTypes.NameIdentifier, UserId.ToString())], "Test")
                )
            );
        context.Setup(c => c.ConnectionId).Returns(connectionId);
        context.Setup(c => c.ConnectionAborted).Returns(CancellationToken.None);
        return context.Object;
    }

    public void EndMusicSession()
    {
        factory.Services.GetRequiredService<MusicPlaybackService>().RemoveTimer(UserId);
        factory.Services.GetRequiredService<MusicPlayerStateManager>().RemoveState(UserId);
        factory.Services.GetRequiredService<MusicActiveDeviceRegistry>().Remove(UserId);
    }
}
