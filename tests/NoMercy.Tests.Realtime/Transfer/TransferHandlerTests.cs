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

using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Realtime.Setup;
using NoMercy.Realtime.Transfer;
using NoMercy.Realtime.Transfer.Music;
using NoMercy.Realtime.Transfer.Video;
using NoMercy.Rune.Engine;
using Xunit;

namespace NoMercy.Tests.Realtime.Transfer;

[Trait("Category", "Unit")]
public sealed class TransferHandlerTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly JsonSerializer Rune = JsonSerializer.Create(RuneJson.Settings);

    private sealed class Music(MusicSession? playing) : IMusicSessions
    {
        public List<string> Calls { get; } = [];

        public MusicSession? ActiveOn(Guid ownerId, string deviceId) =>
            deviceId switch
            {
                "phone" => playing,
                _ => null,
            };

        // The move lands late, so a handler that does not wait for it shows no call.
        public async Task MoveTo(Guid ownerId, string deviceId)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20));
            Calls.Add($"move {deviceId}");
        }

        public void StopOn(Guid ownerId, string deviceId) => Calls.Add($"stop {deviceId}");
    }

    private sealed class Video(VideoSession? playing) : IVideoSessions
    {
        public List<string> Calls { get; } = [];

        public VideoSession? ActiveOn(Guid ownerId, string deviceId) =>
            deviceId switch
            {
                "phone" => playing,
                _ => null,
            };

        // The move lands late, so a handler that does not wait for it shows no call.
        public async Task MoveTo(Guid ownerId, string deviceId)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20));
            Calls.Add($"move {deviceId}");
        }

        public void StopOn(Guid ownerId, string deviceId) => Calls.Add($"stop {deviceId}");
    }

    private sealed class NoKind : ITransferHandler
    {
        public string Kind => "";

        public Task<TransferSnapshot?> Read(Guid ownerId, string deviceId) =>
            Task.FromResult<TransferSnapshot?>(null);

        public Task Start(Guid ownerId, string deviceId, TransferSnapshot snapshot) =>
            Task.CompletedTask;

        public Task Stop(Guid ownerId, string deviceId) => Task.CompletedTask;
    }

    // The fields MusicTransferHandler.kt musicStateOf reads: queue[{id, name, path, cover}], index, position (s).
    [Fact]
    public async Task The_music_state_is_queue_index_and_position_in_seconds()
    {
        MusicSession playing = new(
            [
                new("t-1", "One", "/music/one.flac", "/c/1.jpg"),
                new("t-2", "Two", "/music/two.flac", null),
            ],
            1,
            61.5
        );

        TransferSnapshot snapshot = (
            await new MusicTransferHandler(new Music(playing)).Read(Me, "phone")
        )!;
        JObject state = JObject.FromObject(snapshot.State, Rune);

        snapshot.SessionId.Should().Be($"music:{Me}");
        state["index"]!.Value<int>().Should().Be(1);
        state["position"]!.Value<double>().Should().Be(61.5);
        state["queue"]![0]!["id"]!.Value<string>().Should().Be("t-1");
        state["queue"]![0]!["name"]!.Value<string>().Should().Be("One");
        state["queue"]![0]!["path"]!.Value<string>().Should().Be("/music/one.flac");
        state["queue"]![0]!["cover"]!.Value<string>().Should().Be("/c/1.jpg");
        state["queue"]![1]!["cover"].Should().BeNull();
    }

    // The fields VideoTransferHandler.kt videoStateOf reads: item{type, id, season, episode}, position (s).
    [Fact]
    public async Task The_video_state_is_item_and_position_in_seconds()
    {
        VideoSession playing = new(new("tv", "60808", 1, 3), 754.0);

        TransferSnapshot snapshot = (
            await new VideoTransferHandler(new Video(playing)).Read(Me, "phone")
        )!;
        JObject state = JObject.FromObject(snapshot.State, Rune);

        snapshot.SessionId.Should().Be($"video:{Me}");
        state["position"]!.Value<double>().Should().Be(754.0);
        state["item"]!["type"]!.Value<string>().Should().Be("tv");
        state["item"]!["id"]!.Value<string>().Should().Be("60808");
        state["item"]!["season"]!.Value<int>().Should().Be(1);
        state["item"]!["episode"]!.Value<int>().Should().Be(3);
    }

    // SPEC 12.6: the target builds the same player the source played with.
    [Fact]
    public async Task The_video_state_carries_the_player_setup_as_sent()
    {
        object setup = new
        {
            name = "default-video",
            plugins = new[] { new { id = "volume-memory" } },
        };
        VideoSession playing = new(new("movie", "1", null, null), 10.0, setup);

        TransferSnapshot snapshot = (
            await new VideoTransferHandler(new Video(playing)).Read(Me, "phone")
        )!;
        JObject state = JObject.FromObject(snapshot.State, Rune);

        state["setup"]!["name"]!.Value<string>().Should().Be("default-video");
        state["setup"]!["plugins"]![0]!["id"]!.Value<string>().Should().Be("volume-memory");
    }

    // An old client reports no setup; the target then uses its own default (SPEC 12.3).
    [Fact]
    public async Task A_video_session_without_a_setup_sends_none()
    {
        VideoSession playing = new(new("movie", "1", null, null), 10.0);

        TransferSnapshot snapshot = (
            await new VideoTransferHandler(new Video(playing)).Read(Me, "phone")
        )!;
        JObject state = JObject.FromObject(snapshot.State, Rune);

        (state["setup"]?.Type ?? JTokenType.Null).Should().Be(JTokenType.Null);
    }

    [Fact]
    public async Task A_device_without_a_session_reads_nothing()
    {
        (await new MusicTransferHandler(new Music(null)).Read(Me, "phone")).Should().BeNull();
        (
            await new VideoTransferHandler(new Video(new(new("movie", "1", null, null), 0))).Read(
                Me,
                "tv"
            )
        )
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task Start_moves_the_session_to_the_target_and_stop_ends_it_on_the_source()
    {
        Music music = new(null);
        MusicTransferHandler handler = new(music);

        await handler.Stop(Me, "phone");
        await handler.Start(Me, "tv", new("music:x", new object()));

        music.Calls.Should().Equal("stop phone", "move tv");
    }

    [Fact]
    public void Every_registered_handler_has_a_kind_and_its_own_stop()
    {
        ServiceCollection services = new();
        services.AddRealtime();
        services.AddSingleton<IMusicSessions>(new Music(null));
        services.AddSingleton<IVideoSessions>(new Video(null));

        TransferHandlers handlers = services
            .BuildServiceProvider()
            .GetRequiredService<TransferHandlers>();

        handlers.All.Select(handler => handler.Kind).Should().BeEquivalentTo("music", "video");
    }

    [Fact]
    public void A_handler_without_a_kind_or_a_second_handler_of_one_kind_is_refused()
    {
        Action empty = () => _ = new TransferHandlers([new NoKind()]);
        Action twice = () =>
            _ = new TransferHandlers([
                new MusicTransferHandler(new Music(null)),
                new MusicTransferHandler(new Music(null)),
            ]);

        empty.Should().Throw<InvalidOperationException>();
        twice.Should().Throw<InvalidOperationException>();
    }
}
