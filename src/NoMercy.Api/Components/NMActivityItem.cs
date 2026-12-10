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

using NoMercy.Database.Queries.Activity;
using NoMercy.Rune;

namespace NoMercy.Api.Components;

/// <summary>One line of the owner's activity feed. Values are raw; the client formats time and words.</summary>
public sealed class NMActivityItem : Component<NMActivityItem>
{
    public override string Type => "NMActivityItem";

    public string Category { get; private set; } = string.Empty;
    public string Kind { get; private set; } = string.Empty;
    public DateTime Time { get; private set; }
    public bool Success { get; private set; } = true;
    public string? ErrorCode { get; private set; }
    public string? UserName { get; private set; }
    public string? DeviceName { get; private set; }

    /// <summary>The row's metadata JSON: title, play method and reason, quality, list.</summary>
    public string? Details { get; private set; }

    public static NMActivityItem From(ActivityFeedRow row) =>
        new NMActivityItem().WithId($"activity_{row.Id}").Filled(row);

    private NMActivityItem Filled(ActivityFeedRow row) =>
        With(() =>
        {
            Category = row.Category.ToString();
            Kind = row.Type;
            Time = row.Time;
            Success = row.Success;
            ErrorCode = row.ErrorCode;
            UserName = row.UserName;
            DeviceName = row.DeviceName;
            Details = row.Metadata;
        });
}
