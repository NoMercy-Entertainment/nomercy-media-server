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
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Images;

namespace NoMercy.Tests.Database.Queries.Images;

public sealed class PaletteBackfillQueriesTests
{
    private const string ImageSite = "https://image.tmdb.org/t/p/";
    private const string ImageType = "poster";

    [Fact]
    public async Task Image_backfill_keeps_provider_filter_cursor_order_and_page_size()
    {
        using InMemoryMedia database = new(
            Poster(14, "/later.jpg", ImageSite),
            Poster(11, "/too-early.jpg", ImageSite),
            Poster(12, "/other.jpg", "https://example.com/images/"),
            Poster(13, "/next.jpg", ImageSite)
        );
        await using MediaContext context = database.CreateDbContext();

        List<(int Id, string? Palette)> rows = await PaletteBackfillQueries.PendingImagesAsync(
            context: context,
            cursor: 11,
            batchSize: 1,
            ct: CancellationToken.None
        );

        rows.Select(row => row.Id).Should().Equal(13);
    }

    private static Image Poster(int id, string path, string site) =>
        new()
        {
            Id = id,
            Type = ImageType,
            FilePath = path,
            Site = site,
        };
}
