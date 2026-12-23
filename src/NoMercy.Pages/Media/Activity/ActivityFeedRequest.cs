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

namespace NoMercy.Pages.Media.Activity;

/// <summary>The filter a client sends with QUERY to the activity feed slot. Every field is optional.</summary>
public sealed record ActivityFeedRequest
{
    public const string UserField = "user_id";
    public const string DeviceField = "device_id";
    public const string CategoryField = "category";
    public const string ProblemsField = "problems";

    [JsonProperty(UserField)]
    public Guid? UserId { get; init; }

    [JsonProperty(DeviceField)]
    public Ulid? DeviceId { get; init; }

    [JsonProperty(CategoryField)]
    public ActivityCategory? Category { get; init; }

    /// <summary>Only the rows of what went wrong; a box that is turned off sends null.</summary>
    [JsonProperty(ProblemsField)]
    public bool? ProblemsOnly { get; init; }
}
