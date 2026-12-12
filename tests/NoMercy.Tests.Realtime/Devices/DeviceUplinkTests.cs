using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Devices;

[Trait("Category", "Unit")]
public sealed class DeviceUplinkTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly TimeSpan Debounce = new DeviceUplinkOptions().Debounce;
    private static readonly TimeSpan RetryDelay = new DeviceUplinkOptions().RetryDelay;

    private readonly RecordingPublisher _publisher = new();
    private readonly FakeTimeProvider _time = new(
        new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero)
    );
    private readonly FakeDeviceStore _store = new();
    private readonly FakeAccountDevices _account = new();
    private readonly RecordingLogger<DeviceUplink> _log = new();

    private DeviceUplink Uplink(DeviceUplinkOptions? settings = null) =>
        new(
            _account,
            _store,
            new RealtimeOptions { DeviceUplink = settings ?? new() },
            _time,
            _log
        );

    private DeviceRegistry Registry(DeviceUplink uplink) =>
        new(_publisher, _time, _store, uplink, NullLogger<DeviceRegistry>.Instance);

    private static RealtimeCaller On(string deviceId) =>
        RealtimeCaller.Member(Me, deviceId, TestRoles.Viewer);

    private static DeviceHello Hello(string name, string kind = "tv") =>
        new()
        {
            Name = name,
            Kind = kind,
            App = new() { Platform = "android", Version = "1.0.0" },
            Lan = new() { Ip = "192.0.2.10", Port = 7700 },
            Capabilities = new() { Kinds = ["music", "video"] },
        };

    private static UplinkDevice Row(string deviceId, bool online = true) =>
        new(Me, deviceId, "Device " + deviceId, "tv", ["video"], null, online, null);

    [Fact]
    public async Task Changes_inside_one_debounce_window_go_up_as_one_batch_after_the_window()
    {
        DeviceRegistry devices = Registry(Uplink());
        await devices.Connected(On("tv-1"));
        await devices.Describe(On("tv-1"), Hello("Living room"));
        await devices.Connected(On("phone-1"));
        await devices.Describe(On("phone-1"), Hello("Phone", "phone"));

        _time.Advance(Debounce - TimeSpan.FromMilliseconds(1));
        _account.Reports.Should().BeEmpty("no call goes up inside the window");

        _time.Advance(TimeSpan.FromMilliseconds(1));
        IReadOnlyList<UplinkDevice> batch = _account.Reports.Should().ContainSingle().Subject;
        batch.Select(row => row.DeviceId).Should().BeEquivalentTo("tv-1", "phone-1");

        UplinkDevice tv = batch.Single(row => row.DeviceId == "tv-1");
        tv.UserId.Should().Be(Me);
        tv.Name.Should().Be("Living room");
        tv.Kind.Should().Be("tv");
        tv.Kinds.Should().Equal("music", "video");
        tv.Lan!.Ip.Should().Be("192.0.2.10");
        tv.Online.Should().BeTrue();
        tv.LastSeen.Should().Be(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void The_debounce_window_is_the_named_setting()
    {
        DeviceUplink uplink = Uplink(new() { Debounce = TimeSpan.FromSeconds(1) });

        uplink.Changed(Row("tv-1"));
        _time.Advance(TimeSpan.FromSeconds(1));

        _account.Reports.Should().ContainSingle();
    }

    [Fact]
    public async Task A_device_that_goes_offline_is_sent_with_online_false_and_its_last_seen()
    {
        DeviceRegistry devices = Registry(Uplink());
        await devices.Connected(On("tv-1"));
        await devices.Describe(On("tv-1"), Hello("Living room"));
        _time.Advance(Debounce);

        _time.Advance(TimeSpan.FromMinutes(1));
        await devices.Disconnected(On("tv-1"));
        _time.Advance(Debounce);

        _account.Reports.Should().HaveCount(2);
        UplinkDevice offline = _account.Reports[1].Should().ContainSingle().Subject;
        offline.DeviceId.Should().Be("tv-1");
        offline.Online.Should().BeFalse();
        offline.LastSeen.Should().Be(new DateTimeOffset(2026, 12, 10, 12, 1, 5, TimeSpan.Zero));
    }

    [Fact]
    public void A_refused_row_is_logged_once_and_not_sent_again_by_itself()
    {
        DeviceUplink uplink = Uplink();
        _account.Refuse.Add(new("tv-1", "not a user of this server"));

        uplink.Changed(Row("tv-1"));
        _time.Advance(Debounce);
        uplink.Changed(Row("tv-1"));
        _time.Advance(Debounce);
        _time.Advance(TimeSpan.FromHours(1));

        _account
            .Reports.Should()
            .HaveCount(2, "a refusal is not retried; only a new change sends the row again");
        _log.At(LogLevel.Warning).Where(line => line.Contains("tv-1")).Should().ContainSingle();
    }

    [Fact]
    public void A_failed_call_is_retried_with_backoff()
    {
        DeviceUplink uplink = Uplink();
        _account.FailNext = 2;

        uplink.Changed(Row("tv-1"));
        _time.Advance(Debounce);
        _account.Reports.Should().HaveCount(1);

        _time.Advance(RetryDelay - TimeSpan.FromMilliseconds(1));
        _account.Reports.Should().HaveCount(1, "the first retry waits the retry delay");
        _time.Advance(TimeSpan.FromMilliseconds(1));
        _account.Reports.Should().HaveCount(2);

        _time.Advance(RetryDelay * 2 - TimeSpan.FromMilliseconds(1));
        _account.Reports.Should().HaveCount(2, "the second retry waits twice as long");
        _time.Advance(TimeSpan.FromMilliseconds(1));
        _account.Reports.Should().HaveCount(3);
        _account.Reports[2].Should().ContainSingle().Which.DeviceId.Should().Be("tv-1");

        _time.Advance(TimeSpan.FromHours(1));
        _account.Reports.Should().HaveCount(3, "a call that went through is not sent again");
    }

    [Fact]
    public void A_newer_change_beats_the_row_that_waits_for_a_retry()
    {
        DeviceUplink uplink = Uplink();
        _account.FailNext = 1;

        uplink.Changed(Row("tv-1"));
        _time.Advance(Debounce);
        uplink.Changed(Row("tv-1", online: false));
        _time.Advance(RetryDelay);

        _account.Reports[^1].Should().ContainSingle().Which.Online.Should().BeFalse();
    }

    [Fact]
    public void The_uplink_gives_up_after_the_retry_attempts()
    {
        DeviceUplink uplink = Uplink(
            new() { RetryAttempts = 2, RetryMaxDelay = TimeSpan.FromSeconds(4) }
        );
        _account.FailNext = 10;

        uplink.Changed(Row("tv-1"));
        _time.Advance(Debounce);
        _time.Advance(RetryDelay);
        _time.Advance(TimeSpan.FromSeconds(4));
        _time.Advance(TimeSpan.FromSeconds(4));
        _time.Advance(TimeSpan.FromHours(1));

        _account.Reports.Should().HaveCount(3, "one call and two retries");
    }

    [Fact]
    public async Task A_failing_account_never_blocks_presence()
    {
        DeviceRegistry devices = Registry(Uplink());
        _account.FailNext = 100;

        await devices.Connected(On("tv-1"));
        await devices.Describe(On("tv-1"), Hello("Living room"));
        _time.Advance(Debounce);

        _publisher.Of(DeviceEvents.Online).Should().ContainSingle();
        devices.Find("tv-1")!.IsOnline.Should().BeTrue();
    }

    [Fact]
    public void A_batch_holds_at_most_the_batch_size()
    {
        DeviceUplink uplink = Uplink(new() { BatchSize = 2 });

        foreach (string id in new[] { "a", "b", "c", "d", "e" })
            uplink.Changed(Row(id));
        _time.Advance(Debounce);

        _account.Reports.Select(batch => batch.Count).Should().Equal(2, 2, 1);
    }

    [Fact]
    public void A_row_the_account_would_refuse_as_a_whole_is_not_sent()
    {
        DeviceUplink uplink = Uplink();

        uplink.Changed(Row("tv-1") with { Kind = "chromecast" });
        uplink.Changed(Row("tv-2") with { Name = "" });
        uplink.Changed(Row("tv-3"));
        _time.Advance(Debounce);

        _account
            .Reports.Should()
            .ContainSingle()
            .Which.Should()
            .ContainSingle()
            .Which.DeviceId.Should()
            .Be("tv-3");
    }

    [Fact]
    public void A_row_over_the_account_limits_is_fitted_so_it_never_refuses_the_batch()
    {
        DeviceUplink uplink = Uplink();
        string longName = new('n', AccountDeviceLimits.NameLength + 10);
        string[] manyKinds =
        [
            .. Enumerable.Range(0, AccountDeviceLimits.KindsCount + 5).Select(i => $"kind-{i}"),
        ];
        string longKind = new('k', AccountDeviceLimits.KindLength + 1);

        uplink.Changed(Row("tv-1") with { Name = longName, Kinds = [.. manyKinds, longKind] });
        uplink.Changed(Row(new string('d', AccountDeviceLimits.DeviceIdLength + 1)));
        _time.Advance(Debounce);

        UplinkDevice sent = _account
            .Reports.Should()
            .ContainSingle()
            .Which.Should()
            .ContainSingle()
            .Subject;
        sent.DeviceId.Should().Be("tv-1");
        sent.Name.Should().HaveLength(AccountDeviceLimits.NameLength);
        sent.Kinds.Should().HaveCount(AccountDeviceLimits.KindsCount).And.NotContain(longKind);
    }

    [Fact]
    public async Task At_start_every_stored_device_goes_up_as_offline_in_one_batch()
    {
        _store.Rows["tv-1"] = new(
            "tv-1",
            Me,
            "Living room",
            "tv",
            ["video"],
            true,
            _time.GetUtcNow()
        )
        {
            Lan = new() { Ip = "192.0.2.10", Port = 7700 },
        };
        _store.Rows["phone-1"] = new("phone-1", Me, "Phone", "phone", ["music"], true, null);
        DeviceUplink uplink = Uplink();

        await uplink.SendKnown();
        _account.Reports.Should().BeEmpty();
        _time.Advance(Debounce);

        IReadOnlyList<UplinkDevice> batch = _account.Reports.Should().ContainSingle().Subject;
        batch.Should().HaveCount(2).And.OnlyContain(row => !row.Online);
        batch.Single(row => row.DeviceId == "tv-1").Lan!.Port.Should().Be(7700);
    }
}
