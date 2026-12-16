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
using Moq;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class ManageWritesDataTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();

    private static void SeedCaller(MediaContext context) =>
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

    private static BudgetDatabase NewDatabase() => new(movies: 0, shows: 0, extra: SeedCaller);

    private sealed class DatabaseUserWrites(BudgetDatabase database) : IUserWrites
    {
        public async Task<WriteResult<string>> Create(
            Guid actor,
            NewUser user,
            CancellationToken ct
        )
        {
            await using MediaContext context = database.CreateDbContext();
            context.Users.Add(
                new()
                {
                    Id = user.Id,
                    Email = user.Email,
                    Name = user.Name,
                    Allowed = user.Allowed,
                }
            );
            await context.SaveChangesAsync(ct);

            return WriteResult<string>.Done(user.Name, "User created");
        }

        public Task<PermissionOutcome> SetPermission(
            Guid userId,
            PermissionActor actor,
            string permission,
            bool on,
            CancellationToken ct
        ) => throw new NotSupportedException();
    }

    private sealed class DatabaseLibraryWrites(BudgetDatabase database) : ILibraryFormWrites
    {
        public async Task<WriteResult<Library>> Create(
            NewLibrary library,
            Guid userId,
            CancellationToken ct
        )
        {
            await using MediaContext context = database.CreateDbContext();
            Library created = new()
            {
                Id = Ulid.NewUlid(),
                Title = library.Title!,
                Type = library.Type!,
                Order = 1,
            };
            context.Libraries.Add(created);
            context.LibraryUser.Add(new() { LibraryId = created.Id, UserId = userId });
            await context.SaveChangesAsync(ct);

            return WriteResult<Library>.Done(created, "Library created");
        }

        public Task<WriteResult<FolderLibrary>> AddFolder(
            Ulid libraryId,
            NewFolder folder,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<WriteResult<string>> RemoveFolder(
            Ulid libraryId,
            Ulid folderId,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<WriteResult<string>> Move(int itemId, Ulid folderId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class DatabaseSpecialWrites(BudgetDatabase database) : ISpecialWrites
    {
        public async Task<WriteResult<Special>> Create(Guid userId, CancellationToken ct)
        {
            await using MediaContext context = database.CreateDbContext();
            Special created = new()
            {
                Id = Ulid.NewUlid(),
                Title = "New special",
                TitleSort = "New special",
                Order = 1,
            };
            context.Specials.Add(created);
            await context.SaveChangesAsync(ct);

            return WriteResult<Special>.Done(created, "Special created");
        }

        public Task<WriteResult<string>> Update(
            Ulid specialId,
            SpecialEdit edit,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<WriteResult<bool>> ReplaceItems(
            Ulid specialId,
            IReadOnlyList<SpecialItemChange> items,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> Delete(Ulid specialId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Rescan(Ulid specialId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> SetOrder(Ulid specialId, int order, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Create_ANewUser_TheUsersSlotListsThemAndUserChangeGoesOut()
    {
        BudgetDatabase database = NewDatabase();
        RecordingPublisher publisher = new();
        UsersPageController page = new(new(database), new DatabaseUserWrites(database))
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.UsersManage),
        };

        await page.Create(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                Email = "new@example.test",
                Name = "Newcomer",
            }
        );

        DashboardPages
            .Column(await page.Users(null), "name")
            .Should()
            .Contain("Newcomer");
        publisher.Sent<User>().Should().BeTrue();
    }

    [Fact]
    public async Task Create_ANewLibrary_TheLibrariesSlotListsItAndLibraryChangeGoesOut()
    {
        BudgetDatabase database = NewDatabase();
        RecordingPublisher publisher = new();
        LibrariesPageController page = new(
            new(database),
            Mock.Of<ILibraryWrites>(),
            new DatabaseLibraryWrites(database),
            Mock.Of<IDriverWrites>(),
            new(database)
        )
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.LibraryManage),
        };

        await page.Create(
            new()
            {
                Title = "Documentaries",
                Type = "movie",
                Path = "/media/docs",
                DriverId = Ulid.NewUlid().ToString(),
            }
        );

        DashboardPages.Column(await page.Libraries(null), "title").Should().Equal("Documentaries");
        publisher.Sent<Library>().Should().BeTrue();
    }

    [Fact]
    public async Task Create_ANewSpecial_TheSpecialsSlotListsItAndSpecialChangeGoesOut()
    {
        BudgetDatabase database = NewDatabase();
        RecordingPublisher publisher = new();
        SpecialsPageController page = new(new(database), new DatabaseSpecialWrites(database))
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.SpecialsManage),
        };

        await page.Create();

        DashboardPages.Column(await page.Specials(null), "title").Should().Equal("New special");
        publisher.Sent<Special>().Should().BeTrue();
    }
}
