// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Libraries;

namespace NoMercy.Tests.Database.Queries.Libraries;

public sealed class LibraryScanQueriesTests
{
    private const string DriverName = "Example scan driver";
    private const string FolderPath = "/example/library";
    private static readonly Ulid LibraryId = Ulid.NewUlid();
    private static readonly Ulid FolderId = Ulid.NewUlid();
    private static readonly Ulid DriverId = Ulid.NewUlid();

    [Fact]
    public async Task Startup_and_refresh_read_the_same_untracked_library()
    {
        using InMemoryMedia database = Seed();
        await using MediaContext context = database.CreateDbContext();
        CancellationToken token = CancellationToken.None;

        (await LibraryScanQueries.IdsAsync(context, token)).Should().Equal(LibraryId);
        (await LibraryScanQueries.RefreshIntervalsAsync(context, token))
            .Should()
            .Equal((LibraryId, 17));
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Import_loads_the_requested_library_and_its_folders_as_tracked_rows(
        bool required
    )
    {
        using InMemoryMedia database = Seed();
        await using MediaContext context = database.CreateDbContext();

        Library? library = required switch
        {
            true => await LibraryScanQueries.RequireTrackedWithFoldersAsync(context, LibraryId),
            false => await LibraryScanQueries.FindTrackedWithFoldersAsync(context, LibraryId),
        };

        Assert.NotNull(library);
        library.Id.Should().Be(LibraryId);
        library.FolderLibraries.Should().ContainSingle().Which.Folder.Path.Should().Be(FolderPath);
        context.Entry(library).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task The_required_import_asks_a_different_question_when_the_library_is_missing()
    {
        using InMemoryMedia database = Seed();
        await using MediaContext context = database.CreateDbContext();
        Ulid missing = Ulid.NewUlid();

        Library? optional = await LibraryScanQueries.FindTrackedWithFoldersAsync(context, missing);
        Func<Task> required = () =>
            LibraryScanQueries.RequireTrackedWithFoldersAsync(context, missing);

        optional.Should().BeNull();
        await required.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task An_encode_folder_lookup_loads_its_library_without_tracking()
    {
        using InMemoryMedia database = Seed();
        await using MediaContext context = database.CreateDbContext();

        Folder? folder = await FolderQueries.FindWithLibrariesAsync(
            context,
            FolderId,
            CancellationToken.None
        );

        Assert.NotNull(folder);
        folder.FolderLibraries.Should().ContainSingle().Which.Library.Id.Should().Be(LibraryId);
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task The_folder_batch_loads_drivers_only_for_requested_folders()
    {
        using InMemoryMedia database = Seed();
        await using MediaContext context = database.CreateDbContext();

        Dictionary<Ulid, Folder> folders = await FolderQueries.FindWithDriversAsync(
            context,
            [FolderId, Ulid.NewUlid()],
            CancellationToken.None
        );

        folders.Keys.Should().Equal(FolderId);
        Driver? driver = folders[FolderId].Driver;
        Assert.NotNull(driver);
        driver.Name.Should().Be(DriverName);
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    private static InMemoryMedia Seed() =>
        new(
            new Driver
            {
                Id = DriverId,
                Name = DriverName,
                Type = "local",
            },
            new Library
            {
                Id = LibraryId,
                Title = "Example library",
                AutoRefreshInterval = 17,
            },
            new Folder
            {
                Id = FolderId,
                Path = FolderPath,
                DriverId = DriverId,
            },
            new FolderLibrary(FolderId, LibraryId),
            new Folder
            {
                Id = Ulid.NewUlid(),
                Path = "/example/other",
                DriverId = DriverId,
            }
        );
}
