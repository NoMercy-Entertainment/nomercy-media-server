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
using Microsoft.Extensions.Logging;
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Media;
using NoMercy.Api.Middleware;
using NoMercy.Data.Activity;
using NoMercy.Data.Repositories;
using NoMercy.Data.Requests;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Encoder;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Shows;
using NoMercy.Tests.Database.Queries;
using Xunit;
using IDefaultEncodingPresetLinker = NoMercy.MediaProcessing.Libraries.IDefaultEncodingPresetLinker;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public class LibraryFolderGuardEndpointTests
{
    private static readonly Library Library = new()
    {
        Id = Ulid.NewUlid(),
        Title = "Films",
        Type = "movie",
    };

    private static readonly Folder ExistingFolder = new()
    {
        Id = Ulid.NewUlid(),
        Path = "D:/Media/Films",
        DriverId = Driver.SystemLocalDriverId,
    };

    private static LibrariesController BuildController(InMemoryMedia media)
    {
        Mock<ILibraryRepository> libraryRepository = new();
        libraryRepository
            .Setup(repository => repository.GetLibraryByIdAsync(Library.Id))
            .ReturnsAsync(Library);

        media.Seed(context =>
            context.Folders.Add(
                new()
                {
                    Id = ExistingFolder.Id,
                    Path = ExistingFolder.Path,
                    DriverId = ExistingFolder.DriverId,
                }
            )
        );

        return new(
            libraryRepository.Object,
            Mock.Of<NoMercy.Pages.Dashboard.Actions.ILibraryWrites>(),
            new EncodingPresetQueries(media),
            new FolderQueries(media),
            new FolderEdits(media),
            Mock.Of<IJobDispatcher>(),
            new NoMercy.Database.Queries.Languages.LanguageQueries(
                Mock.Of<IDbContextFactory<MediaContext>>()
            ),
            Mock.Of<IDbContextFactory<MediaContext>>(),
            Mock.Of<IActivityLogger>(),
            Mock.Of<IDefaultEncodingPresetLinker>(),
            Mock.Of<IFileManager>(),
            Mock.Of<IAnimeClassificationAuditService>(),
            Mock.Of<ILogger<LibrariesController>>(),
            Mock.Of<IEventBus>(),
            new ServedFolderRegistry(),
            new LibraryFolderGuard(new NoMercy.Database.Queries.Storage.DriverQueries(media))
        )
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
    }

    [Theory]
    [InlineData("C:/")]
    [InlineData("D:\\")]
    [InlineData("/")]
    public async Task AddFolder_DriveRootOnLocalDriver_Answers400AndStoresNothing(string path)
    {
        InMemoryMedia media = InMemoryMedia.WithLocalDriver();
        LibrariesController controller = BuildController(media);

        IActionResult response = await controller.AddFolder(
            Library.Id,
            new FolderRequest { Path = path, DriverId = Driver.SystemLocalDriverId }
        );

        response.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(400);
        using MediaContext context = media.CreateDbContext();
        context.Folders.Select(folder => folder.Path).Should().Equal(ExistingFolder.Path);
    }

    [Fact]
    public async Task UpdateFolder_ChangedToDriveRoot_Answers400AndKeepsThePath()
    {
        InMemoryMedia media = InMemoryMedia.WithLocalDriver();
        LibrariesController controller = BuildController(media);

        IActionResult response = await controller.UpdateFolder(
            Library.Id,
            ExistingFolder.Id,
            new FolderRequest { Path = "C:/", DriverId = Driver.SystemLocalDriverId }
        );

        response.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(400);
        using MediaContext context = media.CreateDbContext();
        context
            .Folders.Single(folder => folder.Id == ExistingFolder.Id)
            .Path.Should()
            .Be("D:/Media/Films");
    }
}
