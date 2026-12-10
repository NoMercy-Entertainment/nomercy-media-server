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
using NoMercy.Data.Activity;
using NoMercy.Database;
using NoMercy.Database.Models.Users;

namespace NoMercy.Tests.Repositories.Activity;

public class ActivityLogWriterTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly IDbContextFactory<MediaContext> _factory;

    public ActivityLogWriterTests()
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
        _factory = factory.Object;
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task WriteAsync_Activity_StoresOneRowWithEveryField()
    {
        Guid userId = Guid.NewGuid();
        Ulid deviceId = Ulid.NewUlid();
        Ulid mediaId = Ulid.NewUlid();

        await Writer([])
            .WriteAsync(
                new()
                {
                    Category = ActivityCategory.Playback,
                    Type = "playback.stream_started",
                    UserId = userId,
                    DeviceId = deviceId,
                    MediaId = mediaId,
                    Success = false,
                    ErrorCode = "made_up_error",
                    Metadata = "{\"method\":\"transcode\"}",
                }
            );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.Category.Should().Be(ActivityCategory.Playback);
        row.Type.Should().Be("playback.stream_started");
        row.UserId.Should().Be(userId);
        row.DeviceId.Should().Be(deviceId);
        row.MediaId.Should().Be(mediaId);
        row.Success.Should().BeFalse();
        row.ErrorCode.Should().Be("made_up_error");
        row.Metadata.Should().Be("{\"method\":\"transcode\"}");
    }

    [Fact]
    public async Task WriteAsync_EmptyIds_StoresThemAsAbsentInsteadOfDroppingTheRow()
    {
        await Writer([])
            .WriteAsync(
                new()
                {
                    Category = ActivityCategory.Auth,
                    Type = "auth.login",
                    UserId = Guid.Empty,
                    DeviceId = Ulid.Empty,
                    MediaId = Ulid.Empty,
                    Success = false,
                }
            );

        ActivityLog row = Rows().Should().ContainSingle().Subject;
        row.UserId.Should().BeNull();
        row.DeviceId.Should().BeNull();
        row.MediaId.Should().BeNull();
    }

    [Fact]
    public async Task WriteAsync_TwoBroadcasters_PushesTheStoredRowToEach()
    {
        Mock<IActivityHubBroadcaster> first = Broadcaster();
        Mock<IActivityHubBroadcaster> second = Broadcaster();

        await Writer([first.Object, second.Object]).WriteAsync(Auth());

        first.Verify(
            b =>
                b.BroadcastAsync(
                    It.Is<ActivityLog>(r => r.Type == "auth.login"),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        second.Verify(
            b =>
                b.BroadcastAsync(
                    It.Is<ActivityLog>(r => r.Type == "auth.login"),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task WriteAsync_BroadcasterThrows_StillStoresAndReachesTheNextBroadcaster()
    {
        Mock<IActivityHubBroadcaster> throwing = new();
        throwing
            .Setup(b => b.BroadcastAsync(It.IsAny<ActivityLog>(), It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("hub down"));
        Mock<IActivityHubBroadcaster> next = Broadcaster();

        Func<Task> act = () => Writer([throwing.Object, next.Object]).WriteAsync(Auth());

        await act.Should().NotThrowAsync();
        Rows().Should().ContainSingle();
        next.Verify(
            b => b.BroadcastAsync(It.IsAny<ActivityLog>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    private ActivityLogWriter Writer(IEnumerable<IActivityHubBroadcaster> broadcasters) =>
        new(_factory, NullLogger<ActivityLogWriter>.Instance, broadcasters);

    private static ActivityRecordedEvent Auth() =>
        new()
        {
            Category = ActivityCategory.Auth,
            Type = "auth.login",
            UserId = Guid.NewGuid(),
            DeviceId = Ulid.NewUlid(),
        };

    private static Mock<IActivityHubBroadcaster> Broadcaster()
    {
        Mock<IActivityHubBroadcaster> broadcaster = new();
        broadcaster
            .Setup(b => b.BroadcastAsync(It.IsAny<ActivityLog>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return broadcaster;
    }

    private List<ActivityLog> Rows()
    {
        using MediaContext ctx = new(_options);
        return [.. ctx.ActivityLogs.AsNoTracking()];
    }
}
