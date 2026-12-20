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

using Microsoft.AspNetCore.Mvc;
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Media;
using NoMercy.Api.DTOs.Common;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Domain;
using Xunit;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>
/// Issue #710: scan one folder of a library. A folder id alone is not enough because a
/// folder can be linked to several libraries, so the endpoints check the link first.
/// </summary>
[Trait("Category", "Unit")]
public class LibraryFolderScanDispatchTests
{
    private static LibrariesController BuildController(
        Library? library,
        Mock<IJobDispatcher> jobDispatcher
    )
    {
        Mock<ILibraryRepository> libraryRepository = new();
        libraryRepository
            .Setup(repository => repository.GetLibraryByIdAsync(It.IsAny<Ulid>()))
            .ReturnsAsync(library);

        return new(
            libraryRepository.Object,
            Mock.Of<NoMercy.Pages.Dashboard.Actions.ILibraryWrites>(),
            new NoMercy.Database.Queries.Encoder.EncodingPresetQueries(
                Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>()
            ),
            new NoMercy.Database.Queries.Libraries.FolderQueries(
                Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>()
            ),
            new NoMercy.Database.Queries.Libraries.FolderEdits(
                Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>()
            ),
            jobDispatcher.Object,
            new NoMercy.Database.Queries.Languages.LanguageQueries(
                Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>()
            ),
            Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>(),
            Mock.Of<NoMercy.Data.Activity.IActivityLogger>(),
            Mock.Of<NoMercy.MediaProcessing.Libraries.IDefaultEncodingPresetLinker>(),
            Mock.Of<NoMercy.MediaProcessing.Files.IFileManager>(),
            Mock.Of<NoMercy.MediaProcessing.Shows.IAnimeClassificationAuditService>(),
            Mock.Of<Microsoft.Extensions.Logging.ILogger<LibrariesController>>(),
            Mock.Of<NoMercy.Events.IEventBus>(),
            new NoMercy.Api.Middleware.ServedFolderRegistry(),
            new NoMercy.Data.Repositories.LibraryFolderGuard(
                new NoMercy.Database.Queries.Storage.DriverQueries(
                    Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>()
                )
            )
        );
    }

    private static Library LibraryWithFolders(params Folder[] folders)
    {
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Music",
            Type = MediaTypes.MusicMediaType,
        };
        foreach (Folder folder in folders)
            library.FolderLibraries.Add(new(folder.Id, library.Id) { Folder = folder });
        return library;
    }

    private static Folder NewFolder(string path) => new() { Id = Ulid.NewUlid(), Path = path };

    [Fact]
    public async Task RefreshFolder_dispatches_a_rescan_job_for_that_library_and_folder()
    {
        Folder folderA = NewFolder("/mnt/2tb/Music");
        Folder folderB = NewFolder("/mnt/4tb/Music");
        Library library = LibraryWithFolders(folderA, folderB);
        Mock<IJobDispatcher> jobDispatcher = new();

        IActionResult result = await BuildController(library, jobDispatcher)
            .RefreshFolder(library.Id, folderB.Id);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<List<dynamic>> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<List<dynamic>>>()
            .Subject;
        body.Message.Should().Be("Scanning {0} in {1} library.");
        body.Args.Should().Equal("/mnt/4tb/Music", "Music");
        jobDispatcher.Verify(
            dispatcher =>
                dispatcher.DispatchJob(
                    It.Is<LibraryRescanJob>(job =>
                        job.LibraryId == library.Id && job.FolderId == folderB.Id
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task ScanNewFolder_dispatches_a_scan_job_for_that_library_and_folder()
    {
        Folder folderA = NewFolder("/mnt/2tb/Music");
        Folder folderB = NewFolder("/mnt/4tb/Music");
        Library library = LibraryWithFolders(folderA, folderB);
        Mock<IJobDispatcher> jobDispatcher = new();

        IActionResult result = await BuildController(library, jobDispatcher)
            .ScanNewFolder(library.Id, folderA.Id);

        result.Should().BeOfType<OkObjectResult>();
        jobDispatcher.Verify(
            dispatcher =>
                dispatcher.DispatchJob(
                    It.Is<LibraryScanJob>(job =>
                        job.LibraryId == library.Id && job.FolderId == folderA.Id
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task RefreshFolder_unknown_library_returns_404_and_dispatches_nothing()
    {
        Mock<IJobDispatcher> jobDispatcher = new();

        IActionResult result = await BuildController(null, jobDispatcher)
            .RefreshFolder(Ulid.NewUlid(), Ulid.NewUlid());

        result.Should().BeOfType<ObjectResult>().Subject.StatusCode.Should().Be(404);
        jobDispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ScanNewFolder_unknown_library_returns_404_and_dispatches_nothing()
    {
        Mock<IJobDispatcher> jobDispatcher = new();

        IActionResult result = await BuildController(null, jobDispatcher)
            .ScanNewFolder(Ulid.NewUlid(), Ulid.NewUlid());

        result.Should().BeOfType<ObjectResult>().Subject.StatusCode.Should().Be(404);
        jobDispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RefreshFolder_folder_of_another_library_returns_404_and_dispatches_nothing()
    {
        Library library = LibraryWithFolders(NewFolder("/mnt/2tb/Music"));
        Mock<IJobDispatcher> jobDispatcher = new();

        IActionResult result = await BuildController(library, jobDispatcher)
            .RefreshFolder(library.Id, Ulid.NewUlid());

        result.Should().BeOfType<ObjectResult>().Subject.StatusCode.Should().Be(404);
        jobDispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ScanNewFolder_folder_of_another_library_returns_404_and_dispatches_nothing()
    {
        Library library = LibraryWithFolders(NewFolder("/mnt/2tb/Music"));
        Mock<IJobDispatcher> jobDispatcher = new();

        IActionResult result = await BuildController(library, jobDispatcher)
            .ScanNewFolder(library.Id, Ulid.NewUlid());

        result.Should().BeOfType<ObjectResult>().Subject.StatusCode.Should().Be(404);
        jobDispatcher.VerifyNoOtherCalls();
    }
}
