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

using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.Realtime;
using NoMercy.Realtime.Playback;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Unit")]
public class RealtimePlaybackDevicesTests : IDisposable
{
    private const string MusicHub = "musicHub";

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _dbOptions;
    private readonly ConnectedClients _clients = new();
    private readonly RealtimePlaybackDevices _devices;
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly string _deviceId = $"kmp-{Guid.NewGuid()}";
    private readonly string _realtimeConnection = Guid.NewGuid().ToString();

    public RealtimePlaybackDevicesTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;

        using MediaContext context = new(_dbOptions);
        context.Database.EnsureCreated();

        Mock<IHubContext<RealtimeHub>> realtime = new() { DefaultValue = DefaultValue.Mock };
        _devices = new(_clients, new TestDbContextFactory(_dbOptions), realtime.Object);
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task ConnectionFor_DeviceOnlyOnRealtime_AddressesItsRealtimeConnection()
    {
        Device row = Store(_deviceId, _ownerId);

        string? connection = await _devices.ConnectionFor(Call(), MusicHub);

        connection.Should().Be(_realtimeConnection);
        Client standIn = _clients.Clients[_realtimeConnection];
        standIn.Id.Should().Be(row.Id);
        standIn.Sub.Should().Be(_ownerId);
        standIn.Endpoint.Should().Be(RealtimePlaybackDevices.Endpoint);
    }

    [Fact]
    public async Task ConnectionFor_DeviceOnlyOnTheOldHub_KeepsTheOldHubConnection()
    {
        string oldConnection = OpenOldHub();

        string? connection = await _devices.ConnectionFor(Call(), MusicHub);

        connection.Should().Be(oldConnection);
        _clients.Clients.ContainsKey(_realtimeConnection).Should().BeFalse();
    }

    [Fact]
    public async Task ConnectionFor_DeviceOnBothConnections_KeepsTheOldHubConnection()
    {
        Store(_deviceId, _ownerId);
        string oldConnection = OpenOldHub();

        string? connection = await _devices.ConnectionFor(Call(), MusicHub);

        connection.Should().Be(oldConnection);
        _clients.Clients.ContainsKey(_realtimeConnection).Should().BeFalse();
    }

    [Fact]
    public async Task ConnectionFor_DeviceOfAnotherAccount_FindsNoConnection()
    {
        Store(_deviceId, Guid.NewGuid());

        string? connection = await _devices.ConnectionFor(Call(), MusicHub);

        connection.Should().BeNull();
        _clients.Clients.Should().BeEmpty();
    }

    [Fact]
    public async Task ConnectionFor_DeviceWithNoStoredRow_FindsNoConnection()
    {
        string? connection = await _devices.ConnectionFor(Call(), MusicHub);

        connection.Should().BeNull();
    }

    [Fact]
    public async Task Closed_RealtimeConnection_TakesTheDeviceOffTheConnectedClients()
    {
        Store(_deviceId, _ownerId);
        await _devices.ConnectionFor(Call(), MusicHub);

        _devices.Closed(_realtimeConnection);

        _clients.Clients.ContainsKey(_realtimeConnection).Should().BeFalse();
    }

    [Fact]
    public void Closed_OldHubConnectionId_KeepsTheOldHubClient()
    {
        string oldConnection = OpenOldHub();

        _devices.Closed(oldConnection);

        _clients.Clients.ContainsKey(oldConnection).Should().BeTrue();
    }

    private PlaybackCall Call() =>
        new(_ownerId, _deviceId, _realtimeConnection, "StartPlaybackCommand", null);

    private Device Store(string deviceId, Guid ownerId)
    {
        Device row = new()
        {
            DeviceId = deviceId,
            Type = "phone",
            Name = deviceId,
            OwnerUserId = ownerId,
        };
        using MediaContext context = new(_dbOptions);
        if (!context.Users.Any(user => user.Id == ownerId))
            context.Users.Add(new() { Id = ownerId, Email = $"{ownerId}@example.test", Name = "owner" });
        context.Devices.Add(row);
        context.SaveChanges();
        return row;
    }

    private string OpenOldHub()
    {
        string connectionId = Guid.NewGuid().ToString();
        _clients.Clients[connectionId] = new()
        {
            Sub = _ownerId,
            DeviceId = _deviceId,
            Endpoint = "/" + MusicHub,
            Type = "phone",
            Socket = Mock.Of<ISingleClientProxy>(),
        };
        return connectionId;
    }

    private sealed class TestDbContextFactory(DbContextOptions<MediaContext> options)
        : IDbContextFactory<MediaContext>
    {
        public MediaContext CreateDbContext() => new(options);
    }
}
