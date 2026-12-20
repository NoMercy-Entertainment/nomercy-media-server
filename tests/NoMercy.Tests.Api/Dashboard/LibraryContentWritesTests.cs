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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Database.Activity;
using NoMercy.Database.Queries.Libraries;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.Pages.Dashboard.Actions;
using Xunit;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class LibraryContentWritesTests
{
    private readonly Mock<ILibraryRepository> _libraries = new();
    private readonly Mock<IJobDispatcher> _dispatcher = new();

    private LibraryContentWrites Writes() =>
        new(
            _libraries.Object,
            new NoMercy.Database.Queries.Libraries.FolderQueries(
                Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>()
            ),
            _dispatcher.Object,
            Mock.Of<IFilenameParserPipeline>(),
            Mock.Of<IActivityLogger>(),
            NullLogger<LibraryContentWrites>.Instance
        );

    private static NewContent Content(params ContentFile[] files) =>
        new(Ulid.NewUlid(), Ulid.NewUlid(), null, files);

    [Fact]
    public async Task Add_NoFiles_IsRefusedWithTheOldMessageAndLooksNothingUp()
    {
        WriteResult<int> result = await Writes().Add(Content(), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Be(LibraryContentWrites.NoFilesText);
        _libraries.Verify(
            value => value.GetLibraryByIdLiteAsync(It.IsAny<Ulid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Add_FileWithoutPath_IsRefusedWithTheOldMessage()
    {
        WriteResult<int> result = await Writes()
            .Add(Content(new ContentFile("1", " ")), CancellationToken.None);

        result.Message.Should().Be(LibraryContentWrites.NoPathText);
    }

    [Fact]
    public async Task Add_UnknownLibrary_IsNotFoundAndDispatchesNothing()
    {
        WriteResult<int> result = await Writes()
            .Add(Content(new ContentFile("1", "/media/a.mkv")), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.NotFound);
        result.Message.Should().Be(LibraryContentWrites.MissingLibraryText);
        _dispatcher.VerifyNoOtherCalls();
    }
}
