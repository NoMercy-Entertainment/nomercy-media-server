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

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Data.Activity;
using NoMercy.Data.EventHandlers;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.Events.Library;
using NoMercy.Events.Music;
using NoMercy.Events.Playback;

namespace NoMercy.Tests.Repositories.Activity;

public class ActivityEventHandlerTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly InMemoryEventBus _bus = new();
    private readonly ActivityEventHandler _handler;

    public ActivityEventHandlerTests()
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();
        using (SqliteCommand fkOff = _connection.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using (MediaContext ctx = new(_options))
            ctx.Database.EnsureCreated();

        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));

        _handler = new(
            NullLogger<ActivityEventHandler>.Instance,
            _bus,
            new ActivityLogWriter(factory.Object, NullLogger<ActivityLogWriter>.Instance, [])
        );
    }

    public void Dispose()
    {
        _handler.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task EncodingQueued_VideoFile_StoresEncoderQueuedWithFileNameOnly()
    {
        await _bus.PublishAsync(
            new EncodingQueuedEvent
            {
                InputPath = "/media/example/Made Up Movie.mkv",
                MediaKind = EncodingQueuedEvent.VideoKind,
            }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Encoder);
        row.Type.Should().Be("encoder.queued");
        row.UserId.Should().BeNull();
        JObject meta = JObject.Parse(row.Metadata!);
        meta.Value<string>("input").Should().Be("Made Up Movie.mkv");
        meta.Value<string>("media_kind").Should().Be("video");
    }

    [Fact]
    public async Task EncodingStarted_Job_StoresEncoderStartedWithJobProfileAndFileNameOnly()
    {
        await _bus.PublishAsync(
            new EncodingStartedEvent
            {
                JobId = 7,
                InputPath = "/media/example/Made Up Movie.mkv",
                OutputPath = "/out/example",
                ProfileName = "HLS 1080p",
            }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Encoder);
        row.Type.Should().Be("encoder.started");
        JObject meta = JObject.Parse(row.Metadata!);
        meta.Value<int>("job_id").Should().Be(7);
        meta.Value<string>("profile").Should().Be("HLS 1080p");
        meta.Value<string>("input").Should().Be("Made Up Movie.mkv");
    }

    [Fact]
    public async Task EncodingCompleted_Job_StoresEncoderCompletedWithOutputAndSeconds()
    {
        await _bus.PublishAsync(
            new EncodingCompletedEvent
            {
                JobId = 7,
                OutputPath = "/out/example/video.m3u8",
                Duration = TimeSpan.FromSeconds(125),
            }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Encoder);
        row.Type.Should().Be("encoder.completed");
        JObject meta = JObject.Parse(row.Metadata!);
        meta.Value<string>("output").Should().Be("video.m3u8");
        meta.Value<int>("duration_seconds").Should().Be(125);
    }

    [Fact]
    public async Task EncodingFailed_Job_StoresAFailedFailureRowWithTheErrorType()
    {
        await _bus.PublishAsync(
            new EncodingFailedEvent
            {
                JobId = 7,
                InputPath = "/media/example/Made Up Movie.mkv",
                ErrorMessage = "ffmpeg exited with code 1",
                ExceptionType = "EncoderException",
            }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Failure);
        row.Type.Should().Be("encoder.failed");
        row.Success.Should().BeFalse();
        row.ErrorCode.Should().Be("EncoderException");
        JObject.Parse(row.Metadata!).Value<string>("message").Should().Be("ffmpeg exited with code 1");
    }

    [Fact]
    public async Task LibraryScanQueued_Library_StoresScanQueuedWithLibraryId()
    {
        Ulid libraryId = Ulid.NewUlid();

        await _bus.PublishAsync(new LibraryScanQueuedEvent { LibraryId = libraryId });

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Library);
        row.Type.Should().Be("library.scan_queued");
        JObject.Parse(row.Metadata!).Value<string>("library_id").Should().Be(libraryId.ToString());
    }

    [Fact]
    public async Task LibraryScanStarted_Library_StoresScanStartedWithTheLibraryName()
    {
        await _bus.PublishAsync(
            new LibraryScanStartedEvent { LibraryId = Ulid.NewUlid(), LibraryName = "Movies" }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Library);
        row.Type.Should().Be("library.scan_started");
        JObject.Parse(row.Metadata!).Value<string>("library").Should().Be("Movies");
    }

    [Fact]
    public async Task LibraryScanCompleted_Library_StoresScanCompletedWithItemsAndSeconds()
    {
        await _bus.PublishAsync(
            new LibraryScanCompletedEvent
            {
                LibraryId = Ulid.NewUlid(),
                LibraryName = "Movies",
                ItemsFound = 12,
                Duration = TimeSpan.FromSeconds(90),
            }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Library);
        row.Type.Should().Be("library.scan_completed");
        JObject.Parse(row.Metadata!).Value<int>("items").Should().Be(12);
        JObject.Parse(row.Metadata!).Value<int>("duration_seconds").Should().Be(90);
    }

    [Theory]
    [InlineData(
        StreamPhase.Started,
        PlaybackMethod.DirectStream,
        "playback.stream_started",
        "direct_stream"
    )]
    [InlineData(
        StreamPhase.Resumed,
        PlaybackMethod.DirectPlay,
        "playback.stream_resumed",
        "direct_play"
    )]
    [InlineData(
        StreamPhase.Stopped,
        PlaybackMethod.Transcode,
        "playback.stream_stopped",
        "transcode"
    )]
    public async Task PlaybackStream_PhaseAndMethod_StoresTypeAndMethodWithDetails(
        StreamPhase phase,
        PlaybackMethod method,
        string expectedType,
        string expectedMethod
    )
    {
        Guid userId = Guid.NewGuid();
        Ulid deviceId = Ulid.NewUlid();
        Ulid mediaId = Ulid.NewUlid();

        await _bus.PublishAsync(
            new PlaybackStreamEvent
            {
                Phase = phase,
                Method = method,
                Reason = "made up reason",
                UserId = userId,
                DeviceId = deviceId,
                MediaId = mediaId,
                Details = new Dictionary<string, object?> { ["title"] = "Made Up Movie" },
            }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Playback);
        row.Type.Should().Be(expectedType);
        row.UserId.Should().Be(userId);
        row.DeviceId.Should().Be(deviceId);
        row.MediaId.Should().Be(mediaId);
        JObject meta = JObject.Parse(row.Metadata!);
        meta.Value<string>("method").Should().Be(expectedMethod);
        meta.Value<string>("reason").Should().Be("made up reason");
        meta.Value<string>("title").Should().Be("Made Up Movie");
    }

    [Fact]
    public async Task MusicListStarted_Album_StoresAlbumStartedForTheListener()
    {
        Guid userId = Guid.NewGuid();
        Guid listId = Guid.NewGuid();

        await _bus.PublishAsync(
            new MusicListStartedEvent
            {
                UserId = userId,
                ListType = "Album",
                ListId = listId,
                FirstTrack = "Made Up Track",
            }
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Type.Should().Be("music.album_started");
        row.UserId.Should().Be(userId);
        JObject meta = JObject.Parse(row.Metadata!);
        meta.Value<string>("list_id").Should().Be(listId.ToString());
        meta.Value<string>("first_track").Should().Be("Made Up Track");
    }

    [Fact]
    public async Task MusicListStarted_ClientSendsAnUnsafeType_StoresTheGenericListType()
    {
        await _bus.PublishAsync(
            new MusicListStartedEvent
            {
                UserId = Guid.NewGuid(),
                ListType = "album.<script>",
                ListId = Guid.NewGuid(),
            }
        );

        Rows().Should().ContainSingle().Which.Type.Should().Be("music.list_started");
    }

    [Fact]
    public async Task ActivityRecorded_FromTheLogger_StoresTheSameActivity()
    {
        Guid userId = Guid.NewGuid();

        await new ActivityLogger(_bus).LogConnectionAsync(
            "connection.connected",
            userId,
            Ulid.NewUlid()
        );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Connection);
        row.Type.Should().Be("connection.connected");
        row.UserId.Should().Be(userId);
    }

    private List<ActivityLog> Rows()
    {
        using MediaContext ctx = new(_options);
        return [.. ctx.ActivityLogs.AsNoTracking()];
    }
}
