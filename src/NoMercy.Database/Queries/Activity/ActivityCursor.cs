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

using System.Text.Json;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Paging;

namespace NoMercy.Database.Queries.Activity;

/// <summary>
/// The last row of a part of the activity feed, and what the list was narrowed to: the next part
/// is asked by its link alone. Who asks is never in it.
/// </summary>
public sealed record ActivityCursor(
    DateTime Time,
    int Id,
    Guid? UserId,
    Ulid? DeviceId,
    ActivityCategory? Category,
    bool ProblemsOnly = false
)
{
    /// <summary>The mark of the part after <paramref name="part"/>; null when the part was not full.</summary>
    public static string? MarkAfter(
        List<ActivityFeedRow> part,
        int partSize,
        ActivityFeedFilter filter
    ) =>
        (part.Count >= partSize) switch
        {
            true => new ActivityCursor(
                part[^1].Time,
                part[^1].Id,
                filter.UserId,
                filter.DeviceId,
                filter.Category,
                filter.ProblemsOnly
            ).ToMark(),
            false => null,
        };

    /// <summary>The same list from this row on, for the viewer who asks now.</summary>
    public ActivityFeedFilter FilterFor(Guid viewerId, bool viewerIsOwner) =>
        new(viewerId, viewerIsOwner, UserId, DeviceId, Category, ProblemsOnly, After: this);

    public string ToMark() => PageMark.Of(JsonSerializer.Serialize(this));

    /// <summary>The cursor of a mark; null for no mark, or for one this server did not make.</summary>
    public static ActivityCursor? FromMark(string? mark)
    {
        try
        {
            return JsonSerializer.Deserialize<ActivityCursor>(PageMark.PlaceOf(mark));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
