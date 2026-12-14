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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Media;
using NoMercy.Api.Middleware;
using NoMercy.Authorization;
using NoMercy.Data.Activity;
using NoMercy.Data.Repositories;
using NoMercy.Data.Requests;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Events;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Shows;
using Xunit;
using IDefaultEncodingPresetLinker = NoMercy.MediaProcessing.Libraries.IDefaultEncodingPresetLinker;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public class LibraryCreateWithBodyTests
{
    private sealed class Harness
    {
        public Mock<ILibraryRepository> Libraries { get; } = new();
        public Mock<IFolderRepository> Folders { get; } = new();
        public Mock<IJobDispatcher> Jobs { get; } = new();
        public List<string> Calls { get; } = [];
        public Library? Created { get; private set; }
        public LibrariesController Controller { get; }

        public Harness()
        {
            Libraries.Setup(repository => repository.CountAsync(default)).ReturnsAsync(0);
            Libraries
                .Setup(repository =>
                    repository.AddLibraryAsync(It.IsAny<Library>(), It.IsAny<Guid>())
                )
                .Callback<Library, Guid>(
                    (library, _) =>
                    {
                        Created = new()
                        {
                            Id = library.Id,
                            Title = library.Title,
                            Type = library.Type,
                        };
                        Calls.Add("library");
                    }
                )
                .Returns(Task.CompletedTask);

            Folder stored = new();
            Folders
                .SetupSequence(repository =>
                    repository.GetFolderByDriverAndPathAsync(
                        Driver.SystemLocalDriverId,
                        "D:/Media/Shows"
                    )
                )
                .ReturnsAsync((Folder?)null)
                .ReturnsAsync(stored);
            Folders
                .Setup(repository => repository.AddFolderAsync(It.IsAny<Folder>()))
                .Callback<Folder>(folder =>
                {
                    stored.Id = folder.Id;
                    stored.Path = folder.Path;
                    stored.DriverId = folder.DriverId;
                    Calls.Add("folder");
                })
                .ReturnsAsync(1);
            Jobs.Setup(dispatcher => dispatcher.DispatchJob<LibraryScanJob>(It.IsAny<Ulid>()))
                .Callback<Ulid>(_ => Calls.Add("scan"));

            Mock<IDriverRepository> drivers = new();
            drivers
                .Setup(repository => repository.GetDriverByIdAsync(Driver.SystemLocalDriverId))
                .ReturnsAsync(new Driver { Id = Driver.SystemLocalDriverId, Type = "local" });

            Controller = new(
                Libraries.Object,
                Mock.Of<NoMercy.Pages.Dashboard.Actions.ILibraryWrites>(),
                Mock.Of<IEncodingPresetRepository>(),
                Folders.Object,
                Jobs.Object,
                Mock.Of<ILanguageRepository>(),
                Mock.Of<IDbContextFactory<MediaContext>>(),
                Mock.Of<IActivityLogger>(),
                Mock.Of<IDefaultEncodingPresetLinker>(),
                Mock.Of<IFileManager>(),
                Mock.Of<IAnimeClassificationAuditService>(),
                Mock.Of<ILogger<LibrariesController>>(),
                Mock.Of<IEventBus>(),
                new ServedFolderRegistry(),
                new LibraryFolderGuard(drivers.Object)
            );

            ServiceCollection services = new();
            services.AddSingleton(Mock.Of<IUserCache>());
            Controller.ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                },
            };
        }
    }

    private static FolderRequest ShowFolder() =>
        new() { Path = "D:/Media/Shows", DriverId = Driver.SystemLocalDriverId };

    [Fact]
    public async Task Store_WithoutBody_KeepsTheOldDefaults()
    {
        Harness harness = new();

        IActionResult response = await harness.Controller.Store();

        response.Should().BeOfType<OkObjectResult>();
        harness.Created!.Title.Should().Be("Library 1");
        harness.Created.Type.Should().Be("movie");
        harness.Calls.Should().Equal("library");
    }

    [Fact]
    public async Task Store_WithTitleAndType_CreatesTheLibraryWithThem()
    {
        Harness harness = new();

        IActionResult response = await harness.Controller.Store(
            new LibraryCreateRequest { Title = "  Shows  ", Type = "tv" }
        );

        response.Should().BeOfType<OkObjectResult>();
        harness.Created!.Title.Should().Be("Shows");
        harness.Created.Type.Should().Be("tv");
    }

    [Fact]
    public async Task Store_WithFolders_CreatesTheLibraryFirstThenTheFolderThenOneScan()
    {
        Harness harness = new();

        IActionResult response = await harness.Controller.Store(
            new LibraryCreateRequest { Type = "tv", Folders = [ShowFolder()] }
        );

        response.Should().BeOfType<OkObjectResult>();
        harness.Calls.Should().Equal("library", "folder", "scan");
        Ulid createdId = harness.Created!.Id;
        harness.Created.Type.Should().Be("tv");
        harness.Folders.Verify(
            repository =>
                repository.AddFolderLibraryAsync(
                    It.Is<FolderLibrary>(link => link.LibraryId == createdId)
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Store_WithAccess_GrantsTheListedUsers()
    {
        Harness harness = new();
        Guid member = Guid.Parse("00000000-0000-4000-8000-000000000001");

        await harness.Controller.Store(new LibraryCreateRequest { Access = [member] });

        harness.Libraries.Verify(
            repository =>
                repository.GrantLibraryToUsersAsync(
                    harness.Created!.Id,
                    It.Is<IEnumerable<Guid>>(ids => ids.Single() == member)
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Store_UnknownType_Answers400AndCreatesNothing()
    {
        Harness harness = new();

        IActionResult response = await harness.Controller.Store(
            new LibraryCreateRequest { Type = "podcast" }
        );

        response.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(400);
        harness.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Store_DriveRootFolder_Answers400AndCreatesNothing()
    {
        Harness harness = new();

        IActionResult response = await harness.Controller.Store(
            new LibraryCreateRequest
            {
                Folders = [new() { Path = "C:/", DriverId = Driver.SystemLocalDriverId }],
            }
        );

        response.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(400);
        harness.Calls.Should().BeEmpty();
    }
}
