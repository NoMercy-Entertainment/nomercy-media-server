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
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Admin;
using NoMercy.Database;
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Encoder;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "IncompleteEncodes")]
public class RetryIncompleteEncodeDispatchTests
{
    private static TasksController BuildController(
        InMemoryMedia media,
        IJobDispatcher dispatcher
    ) =>
        new(
            null!,
            null!,
            null!,
            new IncompleteEncodeQueries(media),
            new IncompleteEncodeEdits(media),
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            new NoMercy.Api.DashboardWrites.IncompleteEncodeWrites(
                new IncompleteEncodeQueries(media),
                new IncompleteEncodeEdits(media),
                dispatcher
            ),
            null!,
            null!
        )
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Retry_RemovesRowOnlyWhenDispatchSucceeds(bool queueAvailable)
    {
        Ulid folderId = Ulid.NewUlid();
        Ulid libraryId = Ulid.NewUlid();
        IncompleteEncode row = new()
        {
            Id = 42,
            FolderId = folderId.ToString(),
            MediaId = 123,
            Title = "Movie",
            MissingRenditions = "video/h264/1080p",
            AttemptsMade = 1,
            FirstSeenAt = DateTime.UtcNow,
            LastSeenAt = DateTime.UtcNow,
        };
        using InMemoryMedia media = new(
            row,
            new FolderLibrary(folderId, libraryId),
            new VideoFile
            {
                MovieId = 123,
                HostFolder = "/media",
                Filename = "movie.mkv",
            }
        );

        Mock<IJobDispatcher> dispatcher = new();
        if (!queueAvailable)
            dispatcher
                .Setup(d =>
                    d.DispatchJob<VideoEncodeJob>(
                        libraryId,
                        folderId,
                        "123",
                        "/media/movie.mkv",
                        null
                    )
                )
                .Throws(new InvalidOperationException("Queue is not running"));

        IActionResult result = await BuildController(media, dispatcher.Object)
            .RetryIncompleteEncode(row.Id);

        if (queueAvailable)
        {
            result.Should().BeOfType<OkObjectResult>();
            using MediaContext check = media.CreateDbContext();
            check.IncompleteEncodes.Count().Should().Be(0);
        }
        else
        {
            ObjectResult failure = result.Should().BeOfType<ObjectResult>().Subject;
            failure.StatusCode.Should().Be(StatusCodes.Status409Conflict);
            using MediaContext check = media.CreateDbContext();
            check.IncompleteEncodes.Count().Should().Be(1);
        }
    }
}
