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
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardLibraryDataTests
{
    private static readonly Ulid NasId = Ulid.NewUlid();
    private static readonly Ulid MoviesFolder = Ulid.NewUlid();
    private static readonly Ulid ExtrasFolder = Ulid.NewUlid();
    private static readonly Ulid MusicFolder = Ulid.NewUlid();

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: context =>
    {
        context.Drivers.Add(
            new()
            {
                Id = NasId,
                Name = "Nas",
                Type = "smb",
            }
        );
        context.Folders.AddRange(
            new Folder
            {
                Id = MoviesFolder,
                Path = "/media/movies",
                DriverId = NasId,
            },
            new Folder
            {
                Id = ExtrasFolder,
                Path = "/media/extras",
                DriverId = NasId,
            },
            new Folder
            {
                Id = MusicFolder,
                Path = "/media/music",
                DriverId = NasId,
            }
        );
        context.FolderLibrary.AddRange(
            new(MoviesFolder, BudgetDatabase.FilmsId),
            new(ExtrasFolder, BudgetDatabase.FilmsId),
            new(MusicFolder, BudgetDatabase.SongsId)
        );
    });

    private static InboxPageController Inbox(params string[] rights) =>
        new(new(Database), DashboardPages.Settings(), Mock.Of<IInboxWrites>())
        {
            ControllerContext = DashboardPages.As(BudgetDatabase.Caller, rights),
        };

    private static LibraryFoldersPageController Folders(
        IDriverWrites drivers,
        ILibraryFolderAvailability? availability = null
    ) =>
        new(
            queries: new(Database),
            writes: Mock.Of<ILibraryFormWrites>(),
            content: Mock.Of<ILibraryContentWrites>(),
            drivers: drivers,
            availability: availability ?? Mock.Of<ILibraryFolderAvailability>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.LibraryManage),
        };

    [Fact]
    public async Task Folders_ReportsAvailabilityBesideEachStoredPathAsync()
    {
        Mock<ILibraryFolderAvailability> availability = new();
        availability
            .Setup(probe =>
                probe.IsPresentAsync(
                    folderId: MoviesFolder,
                    driverId: NasId,
                    path: "/media/movies",
                    cancellationToken: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        NMDataTable? table = await Folders(Mock.Of<IDriverWrites>(), availability.Object)
            .Folders(BudgetDatabase.FilmsId, sort: null);

        DashboardPages.Column(table, "path").Should().Equal("/media/extras", "/media/movies");
        DashboardPages.Column(table, "available").Should().Equal("false", "true");
    }

    [Fact]
    public async Task Targets_LibraryManageRight_OffersOnlyTheLibrariesTheCallerBelongsTo()
    {
        NMChoiceField? choice = await Inbox(MediaPermissionKeys.LibraryManage).Targets();

        List<string> strings = DashboardSlotReads.Strings(choice);
        strings
            .Should()
            .Contain("dashboard.inbox.assign_to_library")
            .And.Contain(InboxPageController.Assign);
        strings
            .Should()
            .Contain([
                BudgetDatabase.FilmsId.ToString(),
                "Films",
                BudgetDatabase.SongsId.ToString(),
                "Songs",
            ]);
        strings.Should().NotContain(BudgetDatabase.DecoyId.ToString()).And.NotContain("Hidden");
    }

    [Fact]
    public async Task Targets_NoLibraryManageRight_ReturnsNothing()
    {
        (await Inbox().Targets()).Should().BeNull();
    }

    [Fact]
    public async Task AddContent_AnyLibrary_OffersTheDriversAsChoicesAndBlankFields()
    {
        Mock<IDriverWrites> drivers = new();
        drivers
            .Setup(d => d.List(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new DriverView(
                    NasId,
                    "Nas",
                    "smb",
                    null,
                    false,
                    false,
                    3,
                    DateTimeOffset.UnixEpoch,
                    DateTimeOffset.UnixEpoch
                ),
            ]);

        NMContainer? form = await Folders(drivers.Object).AddContent(BudgetDatabase.FilmsId);

        DashboardSlotReads
            .FieldValues(form)
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["folder_path"] = string.Empty,
                    ["folder_driver_id"] = string.Empty,
                }
            );
        DashboardSlotReads
            .Strings(form)
            .Should()
            .Contain([
                "dashboard.libraries.add_folder",
                NasId.ToString(),
                "Nas",
                $"/pages/dashboard/libraries/{BudgetDatabase.FilmsId}/folders",
            ]);
    }

    [Fact]
    public async Task AddFiles_LibraryManageRight_OffersOnlyTheFoldersOfThatLibrary()
    {
        NMContainer? form = await Folders(Mock.Of<IDriverWrites>())
            .AddFiles(BudgetDatabase.FilmsId);

        List<string> strings = DashboardSlotReads.Strings(form);
        strings
            .Should()
            .Contain([
                "dashboard.libraries.add_content",
                $"/pages/dashboard/libraries/{BudgetDatabase.FilmsId}/content",
                MoviesFolder.ToString(),
                "/media/movies (Nas)",
                ExtrasFolder.ToString(),
                "/media/extras (Nas)",
            ]);
        strings.Should().NotContain(MusicFolder.ToString()).And.NotContain("/media/music (Nas)");
        DashboardSlotReads
            .FieldValues(form)
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["content_folder_id"] = string.Empty,
                    ["content_path"] = string.Empty,
                    ["content_match"] = "0",
                }
            );
    }

    [Fact]
    public async Task AddFiles_NoLibraryManageRight_ReturnsNothing()
    {
        LibraryFoldersPageController page = new(
            new(Database),
            Mock.Of<ILibraryFormWrites>(),
            Mock.Of<ILibraryContentWrites>(),
            Mock.Of<IDriverWrites>(),
            Mock.Of<ILibraryFolderAvailability>()
        )
        {
            ControllerContext = DashboardPages.As(),
        };

        (await page.AddFiles(BudgetDatabase.FilmsId)).Should().BeNull();
    }
}
