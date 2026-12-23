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
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Activity;

[Trait("Category", "Unit")]
public sealed class ActivityFeedPartsTests : IDisposable
{
    private const int PartSize = 2;
    private static readonly Guid Viewer = Guid.NewGuid();
    private static readonly Guid OtherUser = Guid.NewGuid();
    private static readonly Ulid Phone = Ulid.NewUlid();
    private static readonly DateTime Evening = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);

    // Two rows share a time, so a part can end between them.
    private readonly InMemoryMedia _media = new(
        Row("first", Viewer, 0),
        Row("second", Viewer, 5),
        Row("third", Viewer, 5),
        Row("other", OtherUser, 7),
        Row("last", Viewer, 9)
    );

    public void Dispose() => _media.Dispose();

    private static ActivityLog Row(string type, Guid user, int minute) =>
        new()
        {
            Category = ActivityCategory.Playback,
            Type = type,
            Time = Evening.AddMinutes(minute),
            UserId = user,
            DeviceId = Phone,
        };

    [Fact]
    public async Task Feed_PartAfterPart_GivesEveryRowOnceNewestFirst()
    {
        List<string> seen = await AllParts(new(Viewer, ViewerIsOwner: true));

        seen.Should().Equal("last", "other", "third", "second", "first");
    }

    [Fact]
    public async Task Feed_MarkOfAnotherUsersList_StillGivesAPlainViewerOnlyTheirOwnRows()
    {
        ActivityCursor stolen = new(Evening.AddMinutes(8), 99, OtherUser, null, null);

        List<ActivityFeedRow> rows = await new ActivityQueries(_media).Feed(
            stolen.FilterFor(Viewer, viewerIsOwner: false),
            10,
            CancellationToken.None
        );

        rows.Select(row => row.Type).Should().Equal("third", "second", "first");
    }

    [Fact]
    public void FromMark_OfAMadeMark_ReturnsTheSameCursor()
    {
        ActivityCursor cursor = new(Evening, 7, Viewer, Phone, ActivityCategory.Playback);

        ActivityCursor.FromMark(cursor.ToMark()).Should().Be(cursor);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("300")]
    [InlineData("not a mark!")]
    public void FromMark_OfNoMarkOrAForeignOne_IsNull(string? mark)
    {
        ActivityCursor.FromMark(mark).Should().BeNull();
    }

    private async Task<List<string>> AllParts(ActivityFeedFilter filter)
    {
        ActivityQueries queries = new(_media);
        List<string> seen = [];
        string? mark;
        do
        {
            List<ActivityFeedRow> part = await queries.Feed(
                filter,
                PartSize,
                CancellationToken.None
            );
            seen.AddRange(part.Select(row => row.Type));
            mark = ActivityCursor.MarkAfter(part, PartSize, filter);
            filter = ActivityCursor.FromMark(mark)?.FilterFor(filter.ViewerId, filter.ViewerIsOwner)
                ?? filter;
        } while (mark is not null && seen.Count < 10);

        return seen;
    }
}
