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
using NoMercy.Data.Activity;
using NoMercy.Database.Models.Users;
using NoMercy.Events;

namespace NoMercy.Tests.Repositories.Activity;

public class ActivityLoggerTests
{
    private readonly InMemoryEventBus _bus = new();
    private readonly List<ActivityRecordedEvent> _published = [];
    private readonly ActivityLogger _logger;

    public ActivityLoggerTests()
    {
        _bus.Subscribe<ActivityRecordedEvent>(
            (activity, _) =>
            {
                _published.Add(activity);
                return Task.CompletedTask;
            }
        );
        _logger = new(_bus);
    }

    [Fact]
    public async Task LogAuthAsync_Success_PublishesAuthActivityNamingUserAndDevice()
    {
        Guid userId = Guid.NewGuid();
        Ulid deviceId = Ulid.NewUlid();

        await _logger.LogAuthAsync("auth.login", userId, deviceId, success: true);

        ActivityRecordedEvent activity = _published.Should().ContainSingle().Subject;
        activity.Category.Should().Be(ActivityCategory.Auth);
        activity.Type.Should().Be("auth.login");
        activity.UserId.Should().Be(userId);
        activity.DeviceId.Should().Be(deviceId);
        activity.Success.Should().BeTrue();
        activity.ErrorCode.Should().BeNull();
    }

    [Fact]
    public async Task LogConnectionAsync_Connected_PublishesConnectionCategory()
    {
        await _logger.LogConnectionAsync("connection.connected", Guid.NewGuid(), Ulid.NewUlid());

        _published.Should().ContainSingle().Which.Category.Should().Be(ActivityCategory.Connection);
    }

    [Fact]
    public async Task LogPlaybackAsync_WithMetadata_SerializesMetadataToJson()
    {
        Ulid mediaId = Ulid.NewUlid();

        await _logger.LogPlaybackAsync(
            "playback.started",
            Guid.NewGuid(),
            Ulid.NewUlid(),
            mediaId,
            new { title = "Made Up Movie", duration_ms = 9_900_000 }
        );

        ActivityRecordedEvent activity = _published.Should().ContainSingle().Subject;
        activity.Category.Should().Be(ActivityCategory.Playback);
        activity.MediaId.Should().Be(mediaId);
        activity.Metadata.Should().Contain("\"title\":\"Made Up Movie\"");
        activity.Metadata.Should().Contain("\"duration_ms\":9900000");
    }

    [Fact]
    public async Task LogConfigurationAsync_ChangedKey_PacksKeyOldAndNewIntoMetadata()
    {
        await _logger.LogConfigurationAsync(
            "config.server_changed",
            Guid.NewGuid(),
            Ulid.NewUlid(),
            configKey: "encoder.default_profile",
            oldValue: "x264",
            newValue: "x265"
        );

        ActivityRecordedEvent activity = _published.Should().ContainSingle().Subject;
        activity.Category.Should().Be(ActivityCategory.Configuration);
        activity.Metadata.Should().Contain("\"key\":\"encoder.default_profile\"");
        activity.Metadata.Should().Contain("\"old_value\":\"x264\"");
        activity.Metadata.Should().Contain("\"new_value\":\"x265\"");
    }

    [Fact]
    public async Task LogFailureAsync_WithErrorCode_PublishesFailedActivityWithMessage()
    {
        await _logger.LogFailureAsync(
            "failure.playback_start",
            Guid.NewGuid(),
            Ulid.NewUlid(),
            errorCode: "transcoder_unavailable",
            message: "FFmpeg returned exit code 2"
        );

        ActivityRecordedEvent activity = _published.Should().ContainSingle().Subject;
        activity.Category.Should().Be(ActivityCategory.Failure);
        activity.Success.Should().BeFalse();
        activity.ErrorCode.Should().Be("transcoder_unavailable");
        activity.Metadata.Should().Contain("\"message\":\"FFmpeg returned exit code 2\"");
    }

    [Fact]
    public async Task LogSystemAsync_ServerWork_PublishesActivityWithoutUserOrDevice()
    {
        await _logger.LogSystemAsync(
            ActivityCategory.Encoder,
            "encoder.completed",
            metadata: new { output = "Made Up Show - S01E01.mkv", duration_seconds = 812 }
        );

        ActivityRecordedEvent activity = _published.Should().ContainSingle().Subject;
        activity.Category.Should().Be(ActivityCategory.Encoder);
        activity.UserId.Should().BeNull();
        activity.DeviceId.Should().BeNull();
        activity.Metadata.Should().Contain("\"output\":\"Made Up Show - S01E01.mkv\"");
    }

    [Fact]
    public async Task LogSystemAsync_Failure_CarriesSuccessFalseAndErrorCode()
    {
        await _logger.LogSystemAsync(
            ActivityCategory.Failure,
            "encoder.failed",
            success: false,
            errorCode: "InvalidOperationException"
        );

        ActivityRecordedEvent activity = _published.Should().ContainSingle().Subject;
        activity.Success.Should().BeFalse();
        activity.ErrorCode.Should().Be("InvalidOperationException");
    }
}
