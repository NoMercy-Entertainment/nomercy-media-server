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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Jobs;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Tests.Realtime.Fakes;
using NoMercyQueue.Core.Progress;
using Xunit;

namespace NoMercy.Tests.Realtime.Jobs;

[Trait("Category", "Unit")]
public sealed class JobProgressRealtimeTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    [Fact]
    public async Task A_job_report_goes_to_the_room_of_that_job_in_the_one_shape()
    {
        RecordingPublisher publisher = new();
        JobProgressPump pump = new(
            new JobProgressChannel(new()),
            publisher,
            VersionStores.CountingFromOne(),
            NullLogger<JobProgressPump>.Instance,
            []
        );

        await pump.SendAsync(new(7, "library-scan", JobState.Running, 40, "Scanning"));

        RecordingPublisher.Sent sent = publisher.Messages.Single();
        sent.Room.Should().Be("job:7");
        sent.Event.Should().Be(JobProgressPump.Event);
        sent.Payload!.ToString(Newtonsoft.Json.Formatting.None)
            .Should()
            .Be(
                "{\"jobId\":7,\"kind\":\"library-scan\",\"state\":\"running\",\"percent\":40.0,\"message\":\"Scanning\"}"
            );
    }

    [Fact]
    public async Task An_encode_report_carries_the_encode_details_in_camel_case()
    {
        RecordingPublisher publisher = new();
        JobProgressPump pump = new(
            new JobProgressChannel(new()),
            publisher,
            VersionStores.CountingFromOne(),
            NullLogger<JobProgressPump>.Instance,
            []
        );

        await pump.SendAsync(
            new(
                7,
                "encode",
                JobState.Running,
                40,
                null,
                Encode: new JobEncode(
                    "Movie",
                    1.5,
                    24.5,
                    "4000kbits/s",
                    45,
                    30,
                    120,
                    300,
                    2,
                    3,
                    ["h264 1080p"],
                    ["aac 2ch"],
                    ["srt"],
                    true,
                    false,
                    "/back.jpg"
                )
            )
        );

        publisher
            .Messages.Single()
            .Payload!.ToString(Newtonsoft.Json.Formatting.None)
            .Should()
            .Be(
                "{\"jobId\":7,\"kind\":\"encode\",\"state\":\"running\",\"percent\":40.0,"
                    + "\"encode\":{\"title\":\"Movie\",\"speed\":1.5,\"fps\":24.5,\"bitrate\":\"4000kbits/s\","
                    + "\"etaSeconds\":45.0,\"elapsedSeconds\":30.0,\"currentTimeSeconds\":120.0,\"durationSeconds\":300.0,"
                    + "\"bundleIndex\":2,\"bundleCount\":3,\"videoStreams\":[\"h264 1080p\"],"
                    + "\"audioStreams\":[\"aac 2ch\"],\"subtitleStreams\":[\"srt\"],\"hasGpu\":true,\"isHdr\":false,"
                    + "\"backdrop\":\"/back.jpg\"}}"
            );
    }

    [Fact]
    public async Task A_step_report_also_carries_done_of_total_as_raw_numbers()
    {
        RecordingPublisher publisher = new();
        JobProgressPump pump = new(
            new JobProgressChannel(new()),
            publisher,
            VersionStores.CountingFromOne(),
            NullLogger<JobProgressPump>.Instance,
            []
        );

        await pump.SendAsync(new(7, "disc-rip", JobState.Running, 50, null, new JobStep(2, 4)));

        publisher
            .Messages.Single()
            .Payload!.ToString(Newtonsoft.Json.Formatting.None)
            .Should()
            .Be(
                "{\"jobId\":7,\"kind\":\"disc-rip\",\"state\":\"running\",\"percent\":50.0,\"step\":{\"done\":2,\"total\":4}}"
            );
    }

    [Theory]
    [InlineData(JobState.Completed)]
    [InlineData(JobState.Failed)]
    public async Task The_room_of_an_ended_job_keeps_no_history(JobState end)
    {
        VersionStore versions = VersionStores.CountingFromOne();
        JobProgressPump pump = new(
            new JobProgressChannel(new()),
            new RecordingPublisher(),
            versions,
            NullLogger<JobProgressPump>.Instance,
            []
        );
        versions.Stamp(new() { Topic = RoomNames.Job(7), Event = JobProgressPump.Event });

        await pump.SendAsync(new(7, "video-encode", end, 100, null));

        versions.Since(RoomNames.Job(7), 1).Reload.Should().BeTrue();
    }

    [Fact]
    public async Task A_report_that_could_not_be_sent_makes_a_returning_client_load_the_job_again()
    {
        VersionStore versions = VersionStores.CountingFromOne();
        Mock<IRealtimePublisher> publisher = new();
        publisher
            .Setup(sender =>
                sender.ToRoom(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object?>())
            )
            .ThrowsAsync(new InvalidOperationException("connection lost"));
        JobProgressPump pump = new(
            new JobProgressChannel(new()),
            publisher.Object,
            versions,
            NullLogger<JobProgressPump>.Instance,
            []
        );
        versions.Stamp(new() { Topic = RoomNames.Job(7), Event = JobProgressPump.Event });

        await pump.SendOneAsync(new(7, "video-encode", JobState.Running, 40, null));

        versions.Since(RoomNames.Job(7), 1).Reload.Should().BeTrue();
    }

    [Fact]
    public async Task The_room_of_a_running_job_keeps_its_history()
    {
        VersionStore versions = VersionStores.CountingFromOne();
        JobProgressPump pump = new(
            new JobProgressChannel(new()),
            new RecordingPublisher(),
            versions,
            NullLogger<JobProgressPump>.Instance,
            []
        );
        versions.Stamp(new() { Topic = RoomNames.Job(7), Event = JobProgressPump.Event });

        await pump.SendAsync(new(7, "video-encode", JobState.Running, 40, null));

        versions.Since(RoomNames.Job(7), 1).Reload.Should().BeFalse();
    }

    [Fact]
    public async Task The_job_list_hears_a_job_start_and_its_end_but_no_progress_between()
    {
        CountingWatcher watcher = new();
        JobProgressPump pump = new(
            new JobProgressChannel(new()),
            new RecordingPublisher(),
            VersionStores.CountingFromOne(),
            NullLogger<JobProgressPump>.Instance,
            [watcher]
        );

        await pump.SendAsync(new(7, "video-encode", JobState.Running, null, null));
        await pump.SendAsync(new(7, "video-encode", JobState.Running, 40, null));
        await pump.SendAsync(new(7, "video-encode", JobState.Completed, 100, null));

        watcher.Count.Should().Be(2);
    }

    private sealed class CountingWatcher : IJobListWatcher
    {
        public int Count { get; private set; }

        public Task JobListChanged()
        {
            Count++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void A_full_buffer_drops_the_oldest_report_at_the_size_the_setting_names()
    {
        JobProgressChannel channel = new(new() { JobProgressBuffer = 2 });

        channel.Publish(new(1, "video-encode", JobState.Running, 10, null));
        channel.Publish(new(1, "video-encode", JobState.Running, 20, null));
        channel.Publish(new(1, "video-encode", JobState.Running, 30, null));

        List<double?> kept = [];
        while (channel.Reader.TryRead(out JobProgress? progress))
            kept.Add(progress.Percent);
        kept.Should().Equal(20, 30);
    }

    [Fact]
    public void Only_the_owner_may_join_a_job_room()
    {
        RoomRights rights = new([]);

        rights
            .CanJoin(RealtimeCaller.Member(Me, "device-1", TestRoles.Owner), RoomNames.Job(7))
            .Should()
            .BeTrue();
        rights
            .CanJoin(RealtimeCaller.Member(Me, "device-1", TestRoles.Viewer), RoomNames.Job(7))
            .Should()
            .BeFalse();
        rights
            .CanJoin(RealtimeCaller.Guest("grant-1", "group-7"), RoomNames.Job(7))
            .Should()
            .BeFalse();
    }
}
