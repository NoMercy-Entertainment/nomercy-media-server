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

using Newtonsoft.Json;
using NoMercy.Database.Models.Users;
using NoMercy.Events;

namespace NoMercy.Data.Activity;

/// <summary>Each call becomes an <see cref="ActivityRecordedEvent"/> on the bus; only ActivityLogWriter stores it.</summary>
public class ActivityLogger(IEventBus eventBus) : IActivityLogger
{
    public Task LogAuthAsync(
        string type,
        Guid userId,
        Ulid deviceId,
        bool success,
        string? errorCode = null,
        object? metadata = null,
        CancellationToken ct = default
    ) =>
        PublishAsync(
            new()
            {
                Category = ActivityCategory.Auth,
                Type = type,
                UserId = userId,
                DeviceId = deviceId,
                Success = success,
                ErrorCode = errorCode,
                Metadata = Serialize(metadata),
            },
            ct
        );

    public Task LogConnectionAsync(
        string type,
        Guid userId,
        Ulid deviceId,
        CancellationToken ct = default
    ) =>
        PublishAsync(
            new()
            {
                Category = ActivityCategory.Connection,
                Type = type,
                UserId = userId,
                DeviceId = deviceId,
            },
            ct
        );

    public Task LogPlaybackAsync(
        string type,
        Guid userId,
        Ulid deviceId,
        Ulid mediaId,
        object? metadata = null,
        CancellationToken ct = default
    ) =>
        PublishAsync(
            new()
            {
                Category = ActivityCategory.Playback,
                Type = type,
                UserId = userId,
                DeviceId = deviceId,
                MediaId = mediaId,
                Metadata = Serialize(metadata),
            },
            ct
        );

    public Task LogConfigurationAsync(
        string type,
        Guid userId,
        Ulid deviceId,
        string configKey,
        object? oldValue,
        object? newValue,
        CancellationToken ct = default
    ) =>
        PublishAsync(
            new()
            {
                Category = ActivityCategory.Configuration,
                Type = type,
                UserId = userId,
                DeviceId = deviceId,
                Metadata = Serialize(
                    new
                    {
                        key = configKey,
                        old_value = oldValue,
                        new_value = newValue,
                    }
                ),
            },
            ct
        );

    public Task LogFailureAsync(
        string type,
        Guid userId,
        Ulid deviceId,
        string errorCode,
        string message,
        Ulid? mediaId = null,
        object? metadata = null,
        CancellationToken ct = default
    ) =>
        PublishAsync(
            new()
            {
                Category = ActivityCategory.Failure,
                Type = type,
                UserId = userId,
                DeviceId = deviceId,
                MediaId = mediaId,
                Success = false,
                ErrorCode = errorCode,
                Metadata = Serialize(new { message, extra = metadata }),
            },
            ct
        );

    public Task LogSystemAsync(
        ActivityCategory category,
        string type,
        Ulid? mediaId = null,
        bool success = true,
        string? errorCode = null,
        object? metadata = null,
        CancellationToken ct = default
    ) =>
        PublishAsync(
            new()
            {
                Category = category,
                Type = type,
                MediaId = mediaId,
                Success = success,
                ErrorCode = errorCode,
                Metadata = Serialize(metadata),
            },
            ct
        );

    private Task PublishAsync(ActivityRecordedEvent activity, CancellationToken ct) =>
        eventBus.PublishAsync(activity, ct);

    private static string? Serialize(object? metadata)
    {
        if (metadata is null)
            return null;
        return JsonConvert.SerializeObject(metadata);
    }
}
