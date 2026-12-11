using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.Realtime.Devices;
using NoMercy.Service.Devices;
using Xunit;

namespace NoMercy.Tests.Service.Devices;

[Trait("Category", "Unit")]
public sealed class DeviceRowStoreTests : IDisposable
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly DeviceRowStore _store;

    private sealed class Factory(DbContextOptions<MediaContext> options)
        : IDbContextFactory<MediaContext>
    {
        public MediaContext CreateDbContext() => new(options);
    }

    public DeviceRowStoreTests()
    {
        _connection = new("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;

        using MediaContext context = new(_options);
        context.Database.EnsureCreated();
        context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF");
        _store = new(new Factory(_options));
    }

    public void Dispose() => _connection.Dispose();

    private Ulid OldRow(string deviceId, string type, Guid owner)
    {
        using MediaContext context = new(_options);
        context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF");
        Device row = new()
        {
            DeviceId = deviceId,
            Type = type,
            Name = "Old " + type,
            OwnerUserId = owner,
        };
        context.Devices.Add(row);
        context.SaveChanges();
        return row.Id;
    }

    private static DeviceHello TvHello() =>
        new()
        {
            Name = "Living room TV",
            Kind = "tv",
            Lan = new() { Ip = "192.168.2.21", Port = 7700 },
            Capabilities = new()
            {
                Screen = true,
                Input = ["dpad"],
                Kinds = ["music", "video"],
                Audio = new() { Codecs = ["aac"], Channels = 6 },
                Video = new()
                {
                    MaxHeight = 2160,
                    Hdr = ["hdr10"],
                    Codecs = ["hevc"],
                },
                CastTarget = true,
            },
        };

    [Fact]
    public async Task A_hello_fills_the_typed_columns_of_the_existing_row_and_keeps_its_ids()
    {
        Ulid id = OldRow("tv-1", "tv", Owner);

        await _store.Save(Owner, "tv-1", TvHello(), Now);

        await using MediaContext context = new(_options);
        Device row = await context.Devices.AsNoTracking().SingleAsync();
        row.Id.Should().Be(id);
        row.DeviceId.Should().Be("tv-1");
        row.Type.Should().Be("tv");
        row.Kind.Should().Be("tv");
        row.Kinds.Should().Equal("music", "video");
        row.Screen.Should().BeTrue();
        row.Input.Should().Equal("dpad");
        row.AudioCodecs.Should().Equal("aac");
        row.AudioChannels.Should().Be(6);
        row.VideoMaxHeight.Should().Be(2160);
        row.Hdr.Should().Equal("hdr10");
        row.VideoCodecs.Should().Equal("hevc");
        row.CastTarget.Should().BeTrue();
        row.LanIp.Should().Be("192.168.2.21");
        row.LanPort.Should().Be(7700);
        row.LastSeen.Should().Be(Now.UtcDateTime);
    }

    [Fact]
    public async Task A_hello_from_an_unknown_device_creates_its_row()
    {
        await _store.Save(Owner, "tv-new", TvHello(), Now);

        StoredDevice stored = (await _store.Find("tv-new"))!;
        stored.OwnerId.Should().Be(Owner);
        stored.Name.Should().Be("Living room TV");
        stored.SpeaksRealtime.Should().BeTrue();
    }

    [Fact]
    public async Task Every_owned_device_is_listed_for_the_account_with_its_lan_address()
    {
        await _store.Save(Owner, "tv-new", TvHello(), Now);
        OldRow("theirs-1", "tv", Other);

        IReadOnlyList<StoredDevice> all = await _store.All();

        all.Select(device => device.Id).Should().BeEquivalentTo("tv-new", "theirs-1");
        all.Single(device => device.Id == "tv-new")
            .Lan.Should()
            .Be(new DeviceLan { Ip = "192.168.2.21", Port = 7700 });
        all.Single(device => device.Id == "theirs-1").Lan.Should().BeNull();
    }

    // compat: a row an old hub wrote after the migration has no Kind; it is derived from Type, as the migration does.
    [Fact]
    public async Task An_old_client_row_is_read_with_its_kind_from_its_type_and_its_own_device_id()
    {
        OldRow("ios-1", "ios", Owner);
        OldRow("theirs-1", "tv", Other);

        StoredDevice stored = (await _store.OwnedBy(Owner)).Should().ContainSingle().Subject;

        stored.Id.Should().Be("ios-1");
        stored.Kind.Should().Be("phone");
        stored.Kinds.Should().Equal("music", "video");
        stored.SpeaksRealtime.Should().BeFalse();
    }

    [Fact]
    public async Task The_old_device_hub_reaches_only_the_connections_of_that_device()
    {
        ConnectedClients clients = new();
        clients.Clients["c-1"] = new Client { DeviceId = "tv-1", Endpoint = "/deviceHub" };
        clients.Clients["c-2"] = new Client { DeviceId = "tv-1", Endpoint = "/musicHub" };
        clients.Clients["c-3"] = new Client { DeviceId = "phone-1", Endpoint = "/deviceHub" };
        Mock<IClientProxy> proxy = new();
        Mock<IHubClients> hubClients = new();
        IReadOnlyList<string>? reached = null;
        hubClients
            .Setup(hub => hub.Clients(It.IsAny<IReadOnlyList<string>>()))
            .Callback<IReadOnlyList<string>>(ids => reached = ids)
            .Returns(proxy.Object);
        Mock<IHubContext<DeviceHub>> hub = new();
        hub.SetupGet(context => context.Clients).Returns(hubClients.Object);

        await new DeviceHubOldDevices(hub.Object, clients).Send(
            "tv-1",
            "transfer.start",
            new { transferId = "tr-1" }
        );

        reached.Should().Equal("c-1");
        proxy.Verify(
            client =>
                client.SendCoreAsync(
                    "transfer.start",
                    It.Is<object?[]>(args => args.Length == 1),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }
}
