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
using System.Net.WebSockets;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Api.WebSockets;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Devices;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using Xunit;

namespace NoMercy.Tests.Api.WebSockets;

/// <summary>
/// WsConnectedAt is not "is the device-bus socket open right now" — it is
/// DeviceDropRuleCronJob's and DeviceListComposer's only record of when a
/// device was last known alive at all, across every connection type
/// (ConnectionHub.OnConnectedAsync writes it from every hub, not just the
/// device-bus one). Unregister used to null it on an ordinary, expected
/// device-bus disconnect — wiping that history even while the device stayed
/// live over MusicHub. Confirmed live, real TV, 2026-09-09: "Tv in
/// woonkamer" was disowned as abandoned, repeatedly, hours apart, while
/// under continuous real MusicHub control the whole time.
/// </summary>
public sealed class DeviceBusRegistryTests : IDisposable
{
    private sealed class SingleConnectionContextFactory : IDbContextFactory<MediaContext>
    {
        private readonly SqliteConnection _connection;

        public SingleConnectionContextFactory()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();
            using SqliteCommand pragma = _connection.CreateCommand();
            pragma.CommandText = "PRAGMA foreign_keys = OFF;";
            pragma.ExecuteNonQuery();

            using MediaContext bootstrap = CreateDbContext();
            bootstrap.Database.EnsureCreated();
        }

        public MediaContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options);

        public Task<MediaContext> CreateDbContextAsync(CancellationToken ct = default) =>
            Task.FromResult(CreateDbContext());

        public void Dispose() => _connection.Dispose();
    }

    private readonly SingleConnectionContextFactory _contextFactory = new();
    private readonly Mock<IHubContext<DeviceHub>> _hubContext = new();
    private readonly Mock<ICastMdnsRegistry> _castMdnsRegistry = new();

    public DeviceBusRegistryTests()
    {
        Mock<IHubClients> clients = new();
        clients.Setup(c => c.User(It.IsAny<string>())).Returns(Mock.Of<IClientProxy>());
        _hubContext.Setup(h => h.Clients).Returns(clients.Object);
        _castMdnsRegistry.Setup(m => m.IsReachable(It.IsAny<string?>())).Returns(false);
    }

    public void Dispose() => _contextFactory.Dispose();

    private DeviceBusRegistry MakeRegistry() =>
        new(
            new DeviceStateRepository(_contextFactory),
            _hubContext.Object,
            _castMdnsRegistry.Object
        );

    private async Task<Device> SeedOwnedDeviceAsync(DateTime wsConnectedAt)
    {
        Guid ownerId = Guid.NewGuid();
        Device device = new()
        {
            DeviceId = "device-drop-regression",
            Fingerprint = "fp-drop-regression",
            Name = "Tv in woonkamer",
            Type = "tv",
            OwnerUserId = ownerId,
            WsConnectedAt = wsConnectedAt,
        };
        await using MediaContext ctx = await _contextFactory.CreateDbContextAsync();
        ctx.Devices.Add(device);
        await ctx.SaveChangesAsync();
        return device;
    }

    [Fact]
    public async Task WithOwnedTvsAsync_AddsOwnedTvsThatAreNotConnectedOnce()
    {
        Device connectedTv = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        Guid ownerId = connectedTv.OwnerUserId!.Value;
        Device sleepingTv = new()
        {
            DeviceId = "sleeping-tv",
            Fingerprint = "fp-sleeping-tv",
            Name = "Bedroom TV",
            Type = "tv",
            OwnerUserId = ownerId,
        };
        await using (MediaContext ctx = await _contextFactory.CreateDbContextAsync())
        {
            ctx.Devices.Add(sleepingTv);
            await ctx.SaveChangesAsync();
        }
        Device phone = new() { DeviceId = "phone", Type = "mobile" };
        Device connectedCopy = new()
        {
            DeviceId = connectedTv.DeviceId.ToUpperInvariant(),
            Type = "tv",
        };

        (List<Device> devices, List<Device> ownedTvs) = await MakeRegistry()
            .WithOwnedTvsAsync(ownerId, [phone, connectedCopy]);

        devices
            .Select(d => d.DeviceId)
            .Should()
            .Equal("phone", connectedCopy.DeviceId, "sleeping-tv");
        ownedTvs.Should().HaveCount(2);
    }

    // The web receiver can reach the server over its public address; its live entry then
    // holds only that address, and a handoff to the TV skipped its LAUNCH (2026-12-01).
    [Fact]
    public async Task ResolveCastAddress_ALiveEntryWithOnlyAPublicAddress_UsesTheStoredLanAddress()
    {
        Device storedTv = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        await using (MediaContext ctx = await _contextFactory.CreateDbContextAsync())
        {
            Device row = await ctx.Devices.SingleAsync(d => d.Id == storedTv.Id);
            row.LanIp = "192.168.2.21";
            await ctx.SaveChangesAsync();
        }
        Device liveEntry = new()
        {
            Id = storedTv.Id,
            DeviceId = storedTv.DeviceId,
            Name = storedTv.Name,
            Type = "tv",
            Ip = "203.0.113.7",
        };
        DeviceBusRegistry registry = MakeRegistry();

        (List<Device> devices, _) = await registry.WithOwnedTvsAsync(
            storedTv.OwnerUserId!.Value,
            [liveEntry]
        );

        registry.ResolveCastAddress(devices.Single()).Should().Be("192.168.2.21");
    }

    [Fact]
    public async Task Unregister_LeavesWsConnectedAtUntouched()
    {
        DateTime seenViaMusicHub = DateTime.UtcNow;
        Device device = await SeedOwnedDeviceAsync(seenViaMusicHub);
        DeviceBusRegistry registry = MakeRegistry();

        // The device-bus socket for this device drops — an ordinary,
        // expected event that happens far more often than a genuine
        // multi-hour absence.
        await registry.Unregister(device.Id, Mock.Of<WebSocket>());

        await using MediaContext ctx = await _contextFactory.CreateDbContextAsync();
        Device reloaded = await ctx.Devices.SingleAsync(d => d.Id == device.Id);
        Assert.Equal(seenViaMusicHub, reloaded.WsConnectedAt);
    }

    [Fact]
    public async Task Unregister_RemovesFromLiveSet_EvenThoughWsConnectedAtSurvives()
    {
        Device device = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        DeviceBusRegistry registry = MakeRegistry();
        WebSocket ws = Mock.Of<WebSocket>(socket => socket.State == WebSocketState.Open);
        await registry.Register(device.Id, ws);
        Assert.True(registry.IsOnline(device.Id));

        await registry.Unregister(device.Id, ws);

        Assert.False(
            registry.IsOnline(device.Id),
            "the live in-memory socket set is a separate concept from the DB's last-seen timestamp — this must still clear"
        );
    }

    [Fact]
    public async Task Unregister_OldSocketLeavesReplacementOnlineAndStatusIntact()
    {
        Device device = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        DeviceBusRegistry registry = MakeRegistry();
        WebSocket oldSocket = Mock.Of<WebSocket>(ws => ws.State == WebSocketState.Open);
        WebSocket replacementSocket = Mock.Of<WebSocket>(ws => ws.State == WebSocketState.Open);

        await registry.Register(device.Id, oldSocket);
        await registry.Register(device.Id, replacementSocket);
        registry.UpdateStatus(device.Id, foreground: true, screenOn: true);

        await registry.Unregister(device.Id, oldSocket);

        Assert.True(registry.IsOnline(device.Id));
        Assert.Equal((true, true), registry.GetStatus(device.Id));
        Assert.True(await registry.SendAsync(device.Id, new { type = "ping" }));
    }

    [Fact]
    public async Task ClosedSocket_IsNotReportedOnline()
    {
        Device device = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        DeviceBusRegistry registry = MakeRegistry();
        WebSocket ws = Mock.Of<WebSocket>(socket => socket.State == WebSocketState.Closed);

        await registry.Register(device.Id, ws);

        Assert.False(registry.IsOnline(device.Id));
    }

    [Fact]
    public async Task ForceClose_ClearsTheStatusOfTheEvictedSocket()
    {
        Device device = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        DeviceBusRegistry registry = MakeRegistry();
        WebSocket ws = Mock.Of<WebSocket>(socket => socket.State == WebSocketState.Open);

        await registry.Register(device.Id, ws);
        registry.UpdateStatus(device.Id, foreground: true, screenOn: true);
        registry.ForceClose(device.Id);

        Assert.False(registry.IsOnline(device.Id));
        Assert.Equal((false, false), registry.GetStatus(device.Id));
    }

    [Fact]
    public async Task StatusFrame_RefreshesThePersistedLastSeenTime()
    {
        DateTime stale = DateTime.UtcNow.AddDays(-8);
        Device device = await SeedOwnedDeviceAsync(stale);
        DeviceBusEndpoint endpoint = new(
            new DeviceStateRepository(_contextFactory),
            null!,
            MakeRegistry(),
            null!,
            null!,
            null!,
            NullLogger<DeviceBusEndpoint>.Instance
        );
        using JsonDocument status = JsonDocument.Parse("{\"type\":\"status\",\"foreground\":true}");
        MethodInfo method = typeof(DeviceBusEndpoint).GetMethod(
            "HandleStatus",
            BindingFlags.Instance | BindingFlags.NonPublic
        )!;

        await (Task)method.Invoke(endpoint, [status.RootElement, device])!;

        await using MediaContext context = await _contextFactory.CreateDbContextAsync();
        Device reloaded = await context.Devices.SingleAsync(d => d.Id == device.Id);
        Assert.True(reloaded.WsConnectedAt > stale);
    }

    private async Task<List<DeviceListItem>> BroadcastedListAsync(
        Device device,
        ConnectedClients connectedClients
    )
    {
        List<DeviceListItem>? sent = null;
        Mock<IClientProxy> proxy = new();
        proxy
            .Setup(p =>
                p.SendCoreAsync(
                    "DeviceListChanged",
                    It.IsAny<object?[]>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<string, object?[], CancellationToken>(
                (_, args, _) => sent = (List<DeviceListItem>)args[0]!
            )
            .Returns(Task.CompletedTask);
        Mock<IHubClients> clients = new();
        clients.Setup(c => c.User(device.OwnerUserId!.Value.ToString())).Returns(proxy.Object);
        _hubContext.Setup(h => h.Clients).Returns(clients.Object);
        DeviceBusRegistry registry = new(
            new DeviceStateRepository(_contextFactory),
            _hubContext.Object,
            _castMdnsRegistry.Object,
            connectedClients
        );

        await registry.BroadcastChange(device.OwnerUserId!.Value);

        return sent!;
    }

    [Fact]
    public async Task BroadcastChange_RowWithoutBusSocketButOnMusicHub_IsListedOnline()
    {
        Device device = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        ConnectedClients connectedClients = new();
        connectedClients.Clients["conn-1"] = new Client
        {
            Id = Ulid.NewUlid(),
            Sub = Guid.NewGuid(),
            DeviceId = device.DeviceId,
            Endpoint = "/musicHub",
        };

        List<DeviceListItem> items = await BroadcastedListAsync(device, connectedClients);

        items.Should().ContainSingle(i => i.DeviceId == device.Id).Which.Online.Should().BeTrue();
    }

    [Fact]
    public async Task BroadcastChange_RowWithoutBusSocketAndOnlyAnotherDeviceOnMusicHub_IsListedOffline()
    {
        Device device = await SeedOwnedDeviceAsync(DateTime.UtcNow);
        ConnectedClients connectedClients = new();
        connectedClients.Clients["conn-1"] = new Client
        {
            Id = Ulid.NewUlid(),
            Sub = Guid.NewGuid(),
            DeviceId = $"other-{Guid.NewGuid()}",
            Endpoint = "/musicHub",
        };

        List<DeviceListItem> items = await BroadcastedListAsync(device, connectedClients);

        items.Should().ContainSingle(i => i.DeviceId == device.Id).Which.Online.Should().BeFalse();
    }

    [Fact]
    public async Task PresenceRefresh_WritesAtMostOncePerFiveMinutes()
    {
        DateTime recent = DateTime.UtcNow.AddMinutes(-1);
        Device device = await SeedOwnedDeviceAsync(recent);
        DeviceStateRepository repository = new(_contextFactory);

        await repository.RefreshPresenceAsync(device.Id);

        await using MediaContext context = await _contextFactory.CreateDbContextAsync();
        Device reloaded = await context.Devices.SingleAsync(d => d.Id == device.Id);
        Assert.Equal(recent, reloaded.WsConnectedAt);
    }
}
