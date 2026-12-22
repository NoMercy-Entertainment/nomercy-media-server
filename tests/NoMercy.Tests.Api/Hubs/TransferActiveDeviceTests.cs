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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Music;
using NoMercy.Api.Hubs.Shared;
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Http;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

/// <summary>A confirmed transfer moves the server's own session to the target, without a command from either device.</summary>
[Trait("Category", "Integration")]
public sealed class TransferActiveDeviceTests : IClassFixture<NoMercyApiFactory>, IAsyncLifetime
{
    private const string MusicHub = "/musicHub";
    private const string VideoHub = "/videoHub";
    private const string TransferId = "transfer-1";
    private const int PositionMs = 15_000;
    private const int SourceVolume = 80;
    private const int TargetVolume = 35;
    private const int MovieId = 129;

    private readonly NoMercyApiFactory _factory;
    private readonly PlaybackTestRig _rig;
    private readonly List<Client> _clients = [];
    private readonly MusicPlayerStateManager _musicStates;
    private readonly VideoPlayerStateManager _videoStates;
    private readonly MusicActiveDeviceRegistry _activeDevices;
    private TransferCoordinator _transfers;
    private string _source = string.Empty;
    private string _target = string.Empty;

    public TransferActiveDeviceTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _factory.CreateClient();
        _rig = new(factory);
        _musicStates = factory.Services.GetRequiredService<MusicPlayerStateManager>();
        _videoStates = factory.Services.GetRequiredService<VideoPlayerStateManager>();
        _activeDevices = factory.Services.GetRequiredService<MusicActiveDeviceRegistry>();
        _transfers = factory.Services.GetRequiredService<TransferCoordinator>();
    }

    public async Task InitializeAsync()
    {
        _source = await _rig.StoreDevice();
        _target = await _rig.StoreDevice();
        await _factory.Services.GetRequiredService<DeviceRegistry>().Connected(CallerOn(_source));
    }

    public Task DisposeAsync()
    {
        _rig.EndMusicSession();
        _videoStates.RemoveState(_rig.UserId);
        _clients.ForEach(_rig.Unregister);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task MusicTransfer_Confirmed_MovesTheSessionToTheTarget()
    {
        Client target = Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();
        PlaylistTrackDto? track = state.CurrentItem;
        DateTime before = DateTime.UtcNow;

        await ConfirmTransfer();

        ShouldPlayMusicOnTheTarget(state);
        state.CurrentItem.Should().BeSameAs(track);
        state.PlayState.Should().BeTrue();
        state.LastActiveHeartbeatUtc.Should().BeOnOrAfter(before);
        state.ActiveDeviceProvenAlive.Should().BeFalse("the first-report window is open");
        MusicPlayerState sent = StatesSentTo(target).Should().ContainSingle().Subject;
        sent.DeviceId.Should().Be(_target);
        sent.VolumePercentage.Should().Be(TargetVolume);
        MessagesSentTo(target, "ChangeDevice").Should().ContainSingle();
    }

    [Fact]
    public async Task MusicTransfer_SixteenSecondsAfterTheSourceReported_TheStalenessPassKeepsTheSession()
    {
        Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();
        User user = _factory.Services.GetRequiredService<IUserCache>().GetUser(_rig.UserId)!;
        _factory.Services.GetRequiredService<MusicPlaybackService>().StartPlaybackTimer(user);
        state.LastActiveHeartbeatUtc = DateTime.UtcNow.AddSeconds(-14);

        await ConfirmTransfer();
        await Task.Delay(TimeSpan.FromSeconds(2));

        state.CurrentItem.Should().NotBeNull("the session is still alive");
        state.PlayState.Should().BeTrue();
        state.DeviceId.Should().Be(_target);
        state.Time.Should().BeGreaterThan(PositionMs, "the staleness pass runs in this same tick");
    }

    [Fact]
    public async Task MusicTransfer_ToADeviceOnlyOnRealtime_NamesItInTheStateAndTheRegistry()
    {
        MusicPlayerState state = PlayMusicOnTheSource();

        await ConfirmTransfer();

        state.DeviceId.Should().Be(_target);
        ActiveMusicDevice().Should().Be(_target);
    }

    [Fact]
    public async Task MusicTransfer_TheTargetClaimedBeforeItsAck_EndsInTheSameState()
    {
        Client target = Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();
        await RequestTransfer();

        await ClaimByTheTarget();
        await Answer(TransferEvents.Ack);

        ShouldPlayMusicOnTheTarget(state);
        StatesSentTo(target).Should().OnlyContain(sent => sent.VolumePercentage == TargetVolume);
        StatesSentTo(target).Should().OnlyContain(sent => sent.Time == PositionMs);
    }

    [Fact]
    public async Task MusicTransfer_TheTargetClaimsAfterItsAck_EndsInTheSameState()
    {
        Client target = Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();

        await ConfirmTransfer();
        ShouldPlayMusicOnTheTarget(state);
        await ClaimByTheTarget();

        ShouldPlayMusicOnTheTarget(state);
        StatesSentTo(target).Should().OnlyContain(sent => sent.VolumePercentage == TargetVolume);
        StatesSentTo(target).Should().OnlyContain(sent => sent.Time == PositionMs);
    }

    [Theory]
    [InlineData("ReportPositionCommand", "positionMs", "99000")]
    [InlineData("ChangeDeviceCommand", "deviceId", "")]
    public async Task MusicTransfer_ALateMessageOfTheSource_LeavesTheSessionOnTheTarget(
        string method,
        string argument,
        string value
    )
    {
        Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();
        await ConfirmTransfer();

        PlaybackResult result = await _rig.Run(
            PlaybackKind.Music,
            _source,
            method,
            new JObject { [argument] = value }
        );

        result.Status.Should().Be(200);
        ShouldPlayMusicOnTheTarget(state);
        state.PlayState.Should().BeTrue();
    }

    [Fact]
    public async Task MusicTransfer_TheSourceSaysItStopped_LeavesTheSessionOnTheTarget()
    {
        Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();
        await ConfirmTransfer();

        RealtimeReply reply = await Send(_source, TransferEvents.Stopped, new());

        reply.Status.Should().Be("accepted");
        ShouldPlayMusicOnTheTarget(state);
        state.PlayState.Should().BeTrue();
    }

    [Fact]
    public async Task MusicTransfer_RefusedForAnUnknownTarget_ChangesNothing()
    {
        MusicPlayerState state = PlayMusicOnTheSource();
        _target = $"kmp-{Guid.NewGuid()}";

        RealtimeReply reply = await AskTransfer();

        reply.Problem!.Status.Should().Be(404);
        ShouldStillPlayMusicOnTheSource(state);
    }

    [Fact]
    public async Task MusicTransfer_FailedByTheTarget_ChangesNothing()
    {
        Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();
        await RequestTransfer();

        await Answer(TransferEvents.Fail);

        ShouldStillPlayMusicOnTheSource(state);
    }

    [Fact]
    public async Task MusicTransfer_TimedOut_ChangesNothingEvenAfterALateAck()
    {
        Connect(MusicHub, _target, TargetVolume);
        MusicPlayerState state = PlayMusicOnTheSource();
        _transfers = ActivatorUtilities.CreateInstance<TransferCoordinator>(
            _factory.Services,
            new RealtimeOptions { Transfer = new() { AckTimeout = TimeSpan.FromMilliseconds(50) } }
        );
        await RequestTransfer();
        await Task.Delay(TimeSpan.FromSeconds(1));

        RealtimeReply late = await Send(_target, TransferEvents.Ack, new());

        late.Problem!.Status.Should().Be(404);
        ShouldStillPlayMusicOnTheSource(state);
    }

    [Fact]
    public async Task VideoTransfer_Confirmed_MovesTheSessionToTheTarget()
    {
        Client target = Connect(VideoHub, _target, TargetVolume);
        VideoPlayerState state = PlayVideoOnTheSource();
        VideoPlaylistResponseDto? item = state.CurrentItem;

        await ConfirmTransfer();

        ShouldPlayVideoOn(_target, state);
        state.CurrentItem.Should().BeSameAs(item);
        MessagesSentTo(target, "ChangeDevice").Should().ContainSingle();
    }

    [Fact]
    public async Task VideoTransfer_ALateReportOfTheSource_LeavesTheSessionOnTheTarget()
    {
        Connect(VideoHub, _target, TargetVolume);
        VideoPlayerState state = PlayVideoOnTheSource();
        await ConfirmTransfer();

        PlaybackResult result = await _rig.Run(
            PlaybackKind.Video,
            _source,
            "SetTime",
            new JObject
            {
                ["video_id"] = (await SeededVideoFileId()).ToString(),
                ["tmdb_id"] = MovieId,
                ["playlist_type"] = "movie",
                ["time"] = 99,
            }
        );

        result.Status.Should().Be(200);
        ShouldPlayVideoOn(_target, state);
    }

    [Fact]
    public async Task VideoTransfer_TheTargetClaimsAsWell_EndsInTheSameState()
    {
        Connect(VideoHub, _target, TargetVolume);
        VideoPlayerState state = PlayVideoOnTheSource();

        await ConfirmTransfer();
        ShouldPlayVideoOn(_target, state);
        PlaybackResult claim = await _rig.Run(
            PlaybackKind.Video,
            _target,
            "ChangeDeviceCommand",
            new JObject { ["deviceId"] = _target }
        );

        claim.Status.Should().Be(200);
        ShouldPlayVideoOn(_target, state);
    }

    [Fact]
    public async Task VideoTransfer_FailedByTheTarget_ChangesNothing()
    {
        Connect(VideoHub, _target, TargetVolume);
        VideoPlayerState state = PlayVideoOnTheSource();
        await RequestTransfer();

        await Answer(TransferEvents.Fail);

        ShouldPlayVideoOn(_source, state);
    }

    private Client Connect(string endpoint, string deviceId, int volume)
    {
        Client client = _rig.Register(endpoint, deviceId);
        client.VolumePercent = volume;
        _clients.Add(client);
        return client;
    }

    private MusicPlayerState PlayMusicOnTheSource()
    {
        MusicPlayerState state = new()
        {
            DeviceId = _source,
            PlayState = true,
            CurrentItem = MakeTrack(),
            CurrentList = new("/music/albums/test", UriKind.Relative),
            Time = PositionMs,
            VolumePercentage = SourceVolume,
            ActiveDeviceProvenAlive = true,
            LastActiveHeartbeatUtc = DateTime.UtcNow.AddSeconds(-5),
        };
        state.DeviceVolumes[_source] = SourceVolume;
        _musicStates.UpdateState(_rig.UserId, state);
        _activeDevices.Set(_rig.UserId, Connect(MusicHub, _source, SourceVolume));
        return state;
    }

    private VideoPlayerState PlayVideoOnTheSource()
    {
        VideoPlayerState state = new()
        {
            DeviceId = _source,
            PlayState = true,
            CurrentItem = new()
            {
                Id = 1,
                TmdbId = MovieId,
                VideoType = "movie",
            },
            CurrentList = new("/movie/129/watch", UriKind.Relative),
            Time = PositionMs,
        };
        _videoStates.UpdateState(_rig.UserId, state);
        Connect(VideoHub, _source, SourceVolume);
        return state;
    }

    private static PlaylistTrackDto MakeTrack() =>
        new(
            new Track
            {
                Id = Guid.NewGuid(),
                Name = "Test Track",
                Duration = "03:00",
                Filename = "test.mp3",
                Folder = "/music/",
                FolderId = Ulid.NewUlid(),
            },
            "US"
        );

    private async Task<Ulid> SeededVideoFileId()
    {
        await using MediaContext context = await _factory
            .Services.GetRequiredService<IDbContextFactory<MediaContext>>()
            .CreateDbContextAsync();
        return await context
            .VideoFiles.Where(file => file.MovieId == MovieId)
            .Select(file => file.Id)
            .FirstAsync();
    }

    private async Task ConfirmTransfer()
    {
        await RequestTransfer();
        await Answer(TransferEvents.Ack);
    }

    private async Task RequestTransfer() => (await AskTransfer()).Status.Should().Be("accepted");

    private Task<RealtimeReply> AskTransfer() =>
        Send(_source, TransferEvents.Request, new() { ["targetDeviceId"] = _target });

    private async Task Answer(string answer) =>
        (await Send(_target, answer, new())).Status.Should().Be("accepted");

    private Task<RealtimeReply> Send(string deviceId, string message, JObject payload)
    {
        payload["transferId"] = TransferId;
        return _transfers.Handle(
            CallerOn(deviceId),
            new()
            {
                Topic = RoomNames.Device(deviceId),
                Event = message,
                Payload = payload,
            }
        );
    }

    private RealtimeCaller CallerOn(string deviceId) =>
        RealtimeCaller.Member(_rig.UserId, deviceId, new HashSet<string>());

    private async Task ClaimByTheTarget()
    {
        PlaybackResult claim = await _rig.Run(
            PlaybackKind.Music,
            _target,
            "ChangeDeviceCommand",
            new JObject { ["deviceId"] = _target }
        );
        claim.Status.Should().Be(200);
    }

    private string? ActiveMusicDevice() =>
        _activeDevices.TryGet(_rig.UserId, out Device? active) switch
        {
            true => active!.DeviceId,
            false => null,
        };

    private void ShouldPlayMusicOnTheTarget(MusicPlayerState state) =>
        ShouldPlayMusicOn(_target, TargetVolume, state);

    private void ShouldStillPlayMusicOnTheSource(MusicPlayerState state)
    {
        ShouldPlayMusicOn(_source, SourceVolume, state);
        state.ActiveDeviceProvenAlive.Should().BeTrue();
    }

    private void ShouldPlayMusicOn(string deviceId, int volume, MusicPlayerState state)
    {
        _musicStates.GetState(_rig.UserId).Should().BeSameAs(state);
        state.DeviceId.Should().Be(deviceId);
        ActiveMusicDevice().Should().Be(deviceId);
        state.VolumePercentage.Should().Be(volume);
        state.Time.Should().Be(PositionMs);
    }

    private void ShouldPlayVideoOn(string deviceId, VideoPlayerState state)
    {
        _videoStates.GetState(_rig.UserId).Should().BeSameAs(state);
        state.DeviceId.Should().Be(deviceId);
        state.Time.Should().Be(PositionMs);
        state.PlayState.Should().BeTrue();
    }

    private static List<object?> MessagesSentTo(Client client, string message) =>
        [
            .. Mock.Get(client.Socket)
                .Invocations.Where(call => call.Arguments[0] as string == message)
                .Select(call => ((object?[])call.Arguments[1])[0]),
        ];

    private static List<MusicPlayerState> StatesSentTo(Client client) =>
        [
            .. MessagesSentTo(client, "MusicPlayerState")
                .Cast<EventPayload<PlayerStateEventElement<MusicPlayerState, MusicEventType>>>()
                .Select(payload => payload.Events[0].Event.State!),
        ];
}
