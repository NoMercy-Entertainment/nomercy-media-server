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
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class AdminLibraryFoldersWritesDataTests
{
    private static readonly Ulid DriverId = Ulid.NewUlid();

    private static void SeedCallerInFilms(MediaContext context)
    {
        context.Users.Add(
            new User
            {
                Id = DashboardPages.Caller,
                Name = "Zed",
                Email = "zed@example.test",
                Allowed = true,
                Manage = true,
            }
        );
        context.LibraryUser.Add(new(BudgetDatabase.FilmsId, DashboardPages.Caller));
    }

    private sealed class DatabaseFolderWrites(BudgetDatabase database) : ILibraryFormWrites
    {
        public Task<WriteResult<Library>> Create(
            NewLibrary library,
            Guid userId,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public async Task<WriteResult<FolderLibrary>> AddFolder(
            Ulid libraryId,
            NewFolder folder,
            CancellationToken ct
        )
        {
            await using MediaContext context = database.CreateDbContext();
            Folder created = new()
            {
                Id = Ulid.NewUlid(),
                Path = folder.Path,
                DriverId = folder.DriverId,
            };
            FolderLibrary link = new(created.Id, libraryId);
            context.Folders.Add(created);
            context.FolderLibrary.Add(link);
            await context.SaveChangesAsync(ct);

            return WriteResult<FolderLibrary>.Done(link, "dashboard.libraries.folder_added");
        }

        public async Task<WriteResult<string>> RemoveFolder(
            Ulid libraryId,
            Ulid folderId,
            CancellationToken ct
        )
        {
            await using MediaContext context = database.CreateDbContext();
            await context
                .FolderLibrary.Where(link =>
                    link.LibraryId == libraryId && link.FolderId == folderId
                )
                .ExecuteDeleteAsync(ct);

            return WriteResult<string>.Done(folderId.ToString(), "Folder removed");
        }

        public Task<WriteResult<string>> Move(int itemId, Ulid folderId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private static LibrariesPageController Page(
        BudgetDatabase database,
        RecordingPublisher publisher
    ) =>
        new(
            new(database),
            Mock.Of<ILibraryWrites>(),
            new DatabaseFolderWrites(database),
            Mock.Of<IDriverWrites>(),
            new(database)
        )
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.LibraryManage),
        };

    private static async Task<string> FolderCountOfFilms(LibrariesPageController page) =>
        DashboardSlotReads.ById(await page.Libraries(null), "folders")[
            $"library_{BudgetDatabase.FilmsId}"
        ];

    [Fact]
    public async Task AddFolder_ToTheFilmsLibrary_TheLibrariesSlotCountsOneMoreFolderAndLibraryChangeGoesOut()
    {
        BudgetDatabase database = new(movies: 0, shows: 0, extra: SeedCallerInFilms);
        RecordingPublisher publisher = new();
        LibrariesPageController page = Page(database, publisher);
        string before = await FolderCountOfFilms(page);

        await page.AddFolder(
            new()
            {
                LibraryId = BudgetDatabase.FilmsId.ToString(),
                Path = "/media/more-films",
                DriverId = DriverId.ToString(),
            }
        );

        before.Should().Be("0");
        (await FolderCountOfFilms(page)).Should().Be("1");
        publisher.Sent<Library>().Should().BeTrue(nameof(Library));
    }

    [Fact]
    public async Task RemoveFolder_FromTheFilmsLibrary_TheLibrariesSlotCountsOneFolderLessAndLibraryChangeGoesOut()
    {
        BudgetDatabase database = new(movies: 0, shows: 0, extra: SeedCallerInFilms);
        RecordingPublisher publisher = new();
        LibrariesPageController page = Page(database, publisher);
        WriteResult<FolderLibrary> added = await new DatabaseFolderWrites(database).AddFolder(
            BudgetDatabase.FilmsId,
            new("/media/old-films", DriverId),
            default
        );
        string before = await FolderCountOfFilms(page);

        await page.RemoveFolder(
            new()
            {
                LibraryId = BudgetDatabase.FilmsId.ToString(),
                FolderId = added.Data!.FolderId.ToString(),
            }
        );

        before.Should().Be("1");
        (await FolderCountOfFilms(page)).Should().Be("0");
        publisher.Sent<Library>().Should().BeTrue(nameof(Library));
    }
}
