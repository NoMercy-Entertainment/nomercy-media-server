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

public sealed class InboxEditsTests : IDisposable
{
    private readonly InMemoryMedia _media = new();
    private readonly InboxEdits _edits;

    public InboxEditsTests() => _edits = new(_media);

    public void Dispose() => _media.Dispose();

    private static InboxItem MakeItem() =>
        new()
        {
            Id = Ulid.NewUlid(),
            SourcePath = "/inbox/some-file.mkv",
            DriverId = Ulid.NewUlid(),
            DetectedType = "movie",
            Status = "NeedsReview",
        };

    private async Task<List<InboxItem>> StoredAsync()
    {
        await using MediaContext fresh = _media.CreateDbContext();
        return await fresh.InboxItems.AsNoTracking().ToListAsync();
    }

    [Fact]
    public async Task DismissAsync_KnownItem_ReturnsTrueAndPersistsDismissedStatus()
    {
        InboxItem item = MakeItem();
        _media.Seed(context => context.InboxItems.Add(item));

        bool found = await _edits.DismissAsync(item.Id);

        found.Should().BeTrue();
        (await StoredAsync()).Single().Status.Should().Be("Dismissed");
    }

    [Fact]
    public async Task DismissAsync_UnknownItem_ReturnsFalseAndLeavesOthersAlone()
    {
        InboxItem item = MakeItem();
        _media.Seed(context => context.InboxItems.Add(item));

        bool found = await _edits.DismissAsync(Ulid.NewUlid());

        found.Should().BeFalse();
        (await StoredAsync()).Single().Status.Should().Be("NeedsReview");
    }

    [Fact]
    public async Task DeleteAsync_KnownItem_ReturnsTrueAndRemovesOnlyThatItem()
    {
        InboxItem toDelete = MakeItem();
        InboxItem toKeep = MakeItem();
        _media.Seed(context => context.InboxItems.AddRange(toDelete, toKeep));

        bool found = await _edits.DeleteAsync(toDelete.Id);

        found.Should().BeTrue();
        (await StoredAsync()).Select(item => item.Id).Should().Equal(toKeep.Id);
    }

    [Fact]
    public async Task DeleteAsync_UnknownItem_ReturnsFalseAndRemovesNothing()
    {
        _media.Seed(context => context.InboxItems.Add(MakeItem()));

        bool found = await _edits.DeleteAsync(Ulid.NewUlid());

        found.Should().BeFalse();
        (await StoredAsync()).Should().HaveCount(1);
    }
}
