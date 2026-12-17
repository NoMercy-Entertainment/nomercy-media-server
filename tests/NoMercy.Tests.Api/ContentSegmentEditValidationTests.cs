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
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Api.Controllers.V1.Encoder;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Segments;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api;

[Trait("Category", "ContentSegmentEditValidation")]
public class ContentSegmentEditValidationTests
{
    [Theory]
    [InlineData(100.0, 50.0)]
    [InlineData(100.0, 100.0)]
    [InlineData(-1.0, 50.0)]
    [InlineData(0.0, -1.0)]
    public async Task EncoderEdit_RejectsInvalidTimesWithoutWriting(double start, double end)
    {
        Mock<IDbContextFactory<MediaContext>> factory = new();
        EncoderContentAnalysisController controller = new(
            null!,
            null,
            null,
            null!,
            new SegmentEdits(factory.Object),
            null!
        );

        IActionResult result = await controller.EditSegment(
            Ulid.NewUlid().ToString(),
            new EditSegmentRequest(start, end)
        );

        ObjectResult response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(400, response.StatusCode);
        factory.Verify(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(100.0, 50.0)]
    [InlineData(100.0, 100.0)]
    [InlineData(-1.0, 50.0)]
    [InlineData(0.0, -1.0)]
    [InlineData(90.0, null)]
    [InlineData(null, 5.0)]
    public async Task MediaEdit_RejectsInvalidMergedTimesWithoutWriting(double? start, double? end)
    {
        Ulid id = Ulid.NewUlid();
        using InMemoryMedia media = new();
        media.Seed(context =>
            context.ContentSegments.Add(
                new ContentSegment
                {
                    Id = id,
                    StartSeconds = 10,
                    EndSeconds = 50,
                }
            )
        );
        ContentSegmentsController controller = new(
            new SegmentEdits(media),
            new SegmentQueries(media)
        );

        IActionResult result = await controller.Update(
            id.ToString(),
            new UpdateContentSegmentRequest(StartSeconds: start, EndSeconds: end)
        );

        ObjectResult response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(400, response.StatusCode);
        using MediaContext check = media.CreateDbContext();
        ContentSegment stored = check.ContentSegments.Single(s => s.Id == id);
        Assert.Equal(10, stored.StartSeconds);
        Assert.Equal(50, stored.EndSeconds);
    }
}
