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
        _list = new(
            _devices,
            _account,
            _signs,
            options,
            _time,
            NullLogger<AccountDeviceList>.Instance
        );
    }

    private readonly FakeDeviceSigns _signs = new();

    [Fact]
    public async Task A_device_carries_the_signs_of_the_old_list()
    {
        await LocalTv();
        _signs.Signs.Add(
            new("tv-1", "fingerprint-tv-1")
            {
                Foreground = true,
                ScreenOn = true,
                CastReachable = true,
            }
        );

        AccountDeviceList.Answer answer = await _list.For(Me, Token, "video");

        DeviceRegistry.ListedDevice tv = answer.Devices.Should().ContainSingle().Subject;
        tv.Fingerprint.Should().Be("fingerprint-tv-1");
        tv.Foreground.Should().BeTrue();
        tv.ScreenOn.Should().BeTrue();
        tv.CastReachable.Should().BeTrue();
        tv.IsRegisteredClient.Should().BeTrue();
    }

    [Fact]
    public async Task A_device_without_a_sign_is_listed_with_every_sign_off()
    {
        await LocalTv();

        AccountDeviceList.Answer answer = await _list.For(Me, Token, "video");

        DeviceRegistry.ListedDevice tv = answer.Devices.Should().ContainSingle().Subject;
        tv.Fingerprint.Should().BeNull();
        tv.Foreground.Should().BeFalse();
        tv.ScreenOn.Should().BeFalse();
        tv.CastReachable.Should().BeFalse();
    }

    [Fact]
    public async Task A_device_that_told_its_state_on_realtime_is_listed_with_it()
    {
        await LocalTv();
        await _devices.State(RealtimeCaller.Member(Me, "tv-1", TestRoles.Viewer), new(true, true));

        AccountDeviceList.Answer answer = await _list.For(Me, Token, "video");

        DeviceRegistry.ListedDevice tv = answer.Devices.Should().ContainSingle().Subject;
        tv.Foreground.Should().BeTrue();
        tv.ScreenOn.Should().BeTrue();
    }

    [Fact]
    public async Task A_cast_device_that_never_ran_the_app_is_listed_as_not_registered()
    {
        _signs.Signs.Add(
            new("cast:abc", "cast:abc")
            {
                Name = "Kitchen speaker",
                CastReachable = true,
                IsRegisteredClient = false,
                Lan = new() { Ip = "192.0.2.20", Port = 8009 },
            }
        );

        AccountDeviceList.Answer answer = await _list.For(Me, Token, "music");

        DeviceRegistry.ListedDevice cast = answer.Devices.Should().ContainSingle().Subject;
        cast.Id.Should().Be("cast:abc");
        cast.Name.Should().Be("Kitchen speaker");
        cast.Kind.Should().Be(DeviceSigning.CastKind);
        cast.Online.Should().BeFalse();
        cast.CastReachable.Should().BeTrue();
        cast.IsRegisteredClient.Should().BeFalse();
        cast.Lan!.Ip.Should().Be("192.0.2.20");
    }

    private async Task LocalTv()
    {
        RealtimeCaller onTv = RealtimeCaller.Member(Me, "tv-1", TestRoles.Viewer);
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
    public async Task No_two_entries_of_one_answer_share_an_id_and_the_local_device_wins()
    {
        await LocalTv();
        _signs.Signs.Add(new("tv-1", "fingerprint-tv-1"));
        _signs.Signs.Add(new("cast:abc", "cast:abc") { IsRegisteredClient = false });
        _account.Remote.Add(Remote("tv-1", _account.ThisServer, "Stale name"));
        _account.Remote.Add(Remote("tv-1", Elsewhere, "Same id elsewhere"));
        _account.Remote.Add(Remote("tv-9", Elsewhere, "Bedroom"));
        _account.Remote.Add(Remote("tv-9", _account.ThisServer, "Bedroom again"));

        AccountDeviceList.Answer answer = await _list.For(Me, Token, null);

        answer.Devices.Select(device => device.Id).Should().OnlyHaveUniqueItems();
        answer.Devices.Select(device => device.Id).Should().Equal("tv-1", "cast:abc", "tv-9");
        answer.Devices[0].Name.Should().Be("Living room");
        answer.Devices[0].Online.Should().BeTrue();
    }

    [Fact]
    public async Task Only_a_device_of_the_old_list_carries_its_mark()
    {
        await LocalTv();
        _signs.Signs.Add(new("cast:abc", "cast:abc") { IsRegisteredClient = false });

        AccountDeviceList.Answer unmarked = await _list.For(Me, Token, null);
        _signs.Signs.Add(new("tv-1", "fingerprint-tv-1"));
        AccountDeviceList.Answer marked = await _list.For(Me, Token, null);

        unmarked.Devices.Single(device => device.Id == "tv-1").InOldList.Should().BeFalse();
        unmarked.Devices.Single(device => device.Id == "cast:abc").InOldList.Should().BeTrue();
        marked.Devices.Single(device => device.Id == "tv-1").InOldList.Should().BeTrue();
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
