using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Devices;

[Trait("Category", "Unit")]
public sealed class AccountDeviceListTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly DeviceServer Elsewhere = new("server-elsewhere", "Elsewhere", true);
    private const string Token = "user-token";

    private readonly FakeTimeProvider _time = new(
        new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero)
    );
    private readonly FakeDeviceStore _store = new();
    private readonly FakeAccountDevices _account = new();
    private readonly DeviceRegistry _devices;
    private readonly AccountDeviceList _list;

    public AccountDeviceListTests()
    {
        RealtimeOptions options = new();
        DeviceUplink uplink = new(
            _account,
            _store,
            options,
            _time,
            NullLogger<DeviceUplink>.Instance
        );
        _devices = new(
            new RecordingPublisher(),
            _time,
            _store,
            uplink,
            NullLogger<DeviceRegistry>.Instance
        );
        _list = new(_devices, _account, options, _time, NullLogger<AccountDeviceList>.Instance);
    }

    private async Task LocalTv()
    {
        RealtimeCaller onTv = RealtimeCaller.Member(Me, "tv-1", isOwner: false);
        await _devices.Connected(onTv);
        await _devices.Describe(
            onTv,
            new()
            {
                Name = "Living room",
                Kind = "tv",
                App = new() { Platform = "android", Version = "1.0.0" },
                Lan = new() { Ip = "192.0.2.10", Port = 7700 },
                Capabilities = new() { Kinds = ["music", "video"] },
            }
        );
    }

    private static DeviceRegistry.ListedDevice Remote(
        string id,
        DeviceServer server,
        string name = "Remote"
    ) => new(id, name, "tv", ["video"], false, null) { Server = server };

    [Fact]
    public async Task The_list_adds_the_users_devices_of_other_servers_marked_with_their_server()
    {
        await LocalTv();
        _account.Remote.Add(Remote("tv-9", Elsewhere, "Bedroom"));

        AccountDeviceList.Answer answer = await _list.For(Me, Token, "video");

        answer.RemoteUnavailable.Should().BeFalse();
        answer.Devices.Select(device => device.Id).Should().Equal("tv-1", "tv-9");
        answer.Devices[0].Server.Should().Be(_account.ThisServer);
        answer.Devices[0].Lan!.Ip.Should().Be("192.0.2.10");
        answer.Devices[1].Server.Should().Be(Elsewhere);
        _account.ListCalls.Should().Equal((Token, "video"));
    }

    [Fact]
    public async Task A_local_device_wins_over_its_own_account_row_and_the_same_id_on_another_server_stays()
    {
        await LocalTv();
        _account.Remote.Add(Remote("tv-1", _account.ThisServer, "Stale name"));
        _account.Remote.Add(Remote("tv-1", Elsewhere, "Same id elsewhere"));

        AccountDeviceList.Answer answer = await _list.For(Me, Token, null);

        answer.Devices.Should().HaveCount(2);
        answer.Devices[0].Name.Should().Be("Living room");
        answer.Devices[0].Online.Should().BeTrue();
        answer.Devices[1].Server.Should().Be(Elsewhere);
    }

    [Fact]
    public async Task An_unreachable_account_gives_the_local_list_marked_remote_unavailable()
    {
        await LocalTv();
        _account.ListFails = true;

        AccountDeviceList.Answer answer = await _list.For(Me, Token, null);

        answer.RemoteUnavailable.Should().BeTrue();
        answer.Devices.Should().ContainSingle().Which.Id.Should().Be("tv-1");
    }

    [Fact]
    public async Task A_slow_account_gives_the_local_list_after_the_named_timeout()
    {
        await LocalTv();
        _account.SlowList = new();

        Task<AccountDeviceList.Answer> pending = _list.For(Me, Token, null);
        _time.Advance(new DeviceUplinkOptions().RemoteListTimeout - TimeSpan.FromMilliseconds(1));
        pending.IsCompleted.Should().BeFalse();

        _time.Advance(TimeSpan.FromMilliseconds(1));
        AccountDeviceList.Answer answer = await pending.WaitAsync(TimeSpan.FromSeconds(5));

        answer.RemoteUnavailable.Should().BeTrue();
        answer.Devices.Should().ContainSingle();
    }

    [Fact]
    public async Task Without_a_user_token_the_account_is_not_asked()
    {
        await LocalTv();

        AccountDeviceList.Answer answer = await _list.For(Me, null, null);

        answer.RemoteUnavailable.Should().BeTrue();
        _account.ListCalls.Should().BeEmpty();
    }
}
