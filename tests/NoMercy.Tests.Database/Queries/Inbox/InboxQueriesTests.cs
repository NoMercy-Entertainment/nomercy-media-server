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
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Inbox;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Inbox;

public sealed class InboxQueriesTests : IDisposable
{
    private readonly InMemoryMedia _media = new();
    private readonly InboxQueries _queries;

    public InboxQueriesTests() => _queries = new(_media);

    public void Dispose() => _media.Dispose();

    private static InboxItem MakeItem(string status, Ulid? id = null) =>
        new()
        {
            Id = id ?? Ulid.NewUlid(),
            SourcePath = "/inbox/some-file.mkv",
            DriverId = Ulid.NewUlid(),
            DetectedType = "movie",
            Status = status,
        };

    [Fact]
    public async Task GetAllAsync_NoStatusFilter_ReturnsEveryItem()
    {
        _media.Seed(context =>
            context.InboxItems.AddRange(MakeItem("NeedsReview"), MakeItem("Done"))
        );

        List<InboxItem> result = await _queries.GetAllAsync(status: null);

        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetAllAsync_WithStatusFilter_ExcludesOtherStatuses()
    {
        InboxItem needsReview = MakeItem("NeedsReview");
        _media.Seed(context => context.InboxItems.AddRange(needsReview, MakeItem("Done")));

        List<InboxItem> result = await _queries.GetAllAsync(status: "NeedsReview");

        result.Should().ContainSingle(item => item.Id == needsReview.Id);
    }

    [Fact]
    public async Task GetAllAsync_OrdersByCreatedAtDescendingThenIdDescending()
    {
        // Fixed, pre-ordered Ulids: two Ulids minted in one millisecond have an
        // unordered random suffix, so the tie-break needs known values.
        Ulid lowerId = Ulid.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAA");
        Ulid higherId = Ulid.Parse("01ARZ3NDEKTSV4RRFFQ69G5FBB");
        InboxItem tieOlder = MakeItem("NeedsReview", lowerId);
        InboxItem tieNewer = MakeItem("NeedsReview", higherId);
        InboxItem newest = MakeItem("NeedsReview");
        DateTime anchor = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        _media.Seed(context =>
        {
            context.InboxItems.AddRange(tieOlder, tieNewer, newest);
            context.SaveChanges();
            SetCreatedAt(context, tieOlder.Id, anchor);
            SetCreatedAt(context, tieNewer.Id, anchor);
            SetCreatedAt(context, newest.Id, anchor.AddHours(1));
        });

        List<InboxItem> result = await _queries.GetAllAsync(status: null);

        result.Select(item => item.Id).Should().Equal(newest.Id, tieNewer.Id, tieOlder.Id);
    }

    private static void SetCreatedAt(MediaContext context, Ulid id, DateTime createdAt) =>
        context.Database.ExecuteSqlInterpolated(
            $"UPDATE InboxItems SET CreatedAt = {createdAt} WHERE Id = {id.ToString()}"
        );

    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        InboxItem? result = await _queries.GetByIdAsync(Ulid.NewUlid());

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetByIdAsync_KnownId_ReturnsThatItemOnly()
    {
        InboxItem wanted = MakeItem("NeedsReview");
        _media.Seed(context => context.InboxItems.AddRange(wanted, MakeItem("NeedsReview")));

        InboxItem? result = await _queries.GetByIdAsync(wanted.Id);

        result!.Id.Should().Be(wanted.Id);
    }
}
