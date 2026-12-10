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

using NoMercy.Database.Models.Users;
using NoMercy.Events;

namespace NoMercy.Data.Activity;

/// <summary>One line of the owner's activity log, on its way to the one writer.</summary>
public sealed class ActivityRecordedEvent : EventBase
{
    public override string Source => "Activity";

    public required ActivityCategory Category { get; init; }
    public required string Type { get; init; }
    public DateTime Time { get; init; } = DateTime.UtcNow;
    public Guid? UserId { get; init; }
    public Ulid? DeviceId { get; init; }
    public Ulid? MediaId { get; init; }
    public bool Success { get; init; } = true;
    public string? ErrorCode { get; init; }

    /// <summary>JSON, as the column stores it.</summary>
    public string? Metadata { get; init; }
}
