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
using Moq;
using NoMercy.Data.Services;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.MediaProcessing.Inbox;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.Storage;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.Repositories;

public sealed class InboxAssignerTests : IDisposable
{
    private readonly InMemoryMedia _media = new();
    private readonly InboxAssigner _assigner;

    public InboxAssignerTests()
    {
        Mock<IStorageDriver> driver = new();
        Mock<IStorage> storage = new();
        storage.Setup(s => s.Driver).Returns(driver.Object);
        storage.Setup(s => s.GetFullPath(It.IsAny<string>())).Returns<string>(path => path);
        Mock<IStorageFactory> factory = new();
        factory
            .Setup(f => f.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(storage.Object);
        _assigner = new(_media, new(factory.Object, new Mock<JobDispatcher>().Object));
    }

    public void Dispose() => _media.Dispose();

    private static CandidateMatch Match() =>
        new()
        {
            Provider = "tmdb",
            ExternalId = "123",
            Title = "Example",
        };

    private static InboxDestination DestinationFor(InboxItem item) =>
        new()
        {
            LibraryId = Ulid.NewUlid(),
            FolderId = Ulid.NewUlid(),
            ProfileId = Ulid.NewUlid(),
            DriverId = item.DriverId,
            FolderPath = "/library",
        };

    [Fact]
    public async Task AssignAsync_UnknownItem_ReturnsNull()
    {
        InboxItem? result = await _assigner.AssignAsync(
            Ulid.NewUlid(),
            "movie",
            Match(),
            DestinationFor(new() { DriverId = Ulid.NewUlid() })
        );

        result.Should().BeNull();
    }

    [Fact]
    public async Task AssignAsync_KnownItem_SavesTheImportedRowWithoutAddingASecondOne()
    {
        InboxItem item = new()
        {
            Id = Ulid.NewUlid(),
            SourcePath = "inbox/example.mkv",
            DriverId = Ulid.NewUlid(),
            DetectedType = "unknown",
            Status = "NeedsReview",
        };
        _media.Seed(context => context.InboxItems.Add(item));
        InboxDestination destination = DestinationFor(item);

        InboxItem? result = await _assigner.AssignAsync(item.Id, "movie", Match(), destination);

        await using MediaContext fresh = _media.CreateDbContext();
        List<InboxItem> stored = await fresh.InboxItems.AsNoTracking().ToListAsync();
        result!.Status.Should().Be("Imported");
        stored.Should().ContainSingle();
        stored[0].Status.Should().Be("Imported");
        stored[0].DetectedType.Should().Be("movie");
        stored[0].TargetFolderId.Should().Be(destination.FolderId);
    }
}
