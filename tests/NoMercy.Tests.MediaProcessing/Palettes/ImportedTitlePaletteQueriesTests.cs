// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Images;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Palettes;

public sealed class ImportedTitlePaletteQueriesTests
{
    private const int Owner = 42;
    private const int OtherOwner = 43;
    private const string Finished = "{}";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Related_titles_need_an_empty_palette_and_the_requested_owner(bool show)
    {
        using InMemoryMedia media = new(
            new Similar { Id = 1, TvFromId = Owner },
            new Similar { Id = 2, MovieFromId = Owner },
            new Similar
            {
                Id = 3,
                MediaId = 99,
                MovieFromId = Owner,
                _colorPalette = Finished,
            },
            new Recommendation { Id = 4, TvFromId = Owner },
            new Recommendation { Id = 5, MovieFromId = Owner },
            new Recommendation { Id = 6, TvFromId = OtherOwner }
        );
        await using MediaContext context = media.CreateDbContext();

        if (show)
        {
            (await ImportedTitlePaletteQueries.ShowSimilarAsync(context, Owner)).Should().Equal(1);
            (await ImportedTitlePaletteQueries.ShowRecommendationsAsync(context, Owner))
                .Should()
                .Equal(4);
            return;
        }

        (await ImportedTitlePaletteQueries.MovieSimilarAsync(context, Owner)).Should().Equal(2);
        (await ImportedTitlePaletteQueries.MovieRecommendationsAsync(context, Owner))
            .Should()
            .Equal(5);
    }

    [Fact]
    public async Task Images_use_each_owners_foreign_key_and_skip_finished_palettes()
    {
        using InMemoryMedia media = new(
            ImageRow(1, tvId: Owner),
            ImageRow(2, movieId: Owner),
            ImageRow(3, seasonId: Owner),
            ImageRow(4, episodeId: Owner),
            ImageRow(5, episodeId: OtherOwner),
            ImageRow(6, episodeId: Owner, palette: Finished)
        );
        await using MediaContext context = media.CreateDbContext();

        (await ImportedTitlePaletteQueries.ShowImagesAsync(context, Owner)).Should().Equal(1);
        (await ImportedTitlePaletteQueries.MovieImagesAsync(context, Owner)).Should().Equal(2);
        (await ImportedTitlePaletteQueries.SeasonImagesAsync(context, Owner)).Should().Equal(3);
        (await ImportedTitlePaletteQueries.EpisodeImagesAsync(context, Owner)).Should().Equal(4);
    }

    private static Image ImageRow(
        int id,
        int? tvId = null,
        int? movieId = null,
        int? seasonId = null,
        int? episodeId = null,
        string? palette = null
    ) =>
        new()
        {
            Id = id,
            FilePath = $"/image-{id}.jpg",
            Type = "poster",
            TvId = tvId,
            MovieId = movieId,
            SeasonId = seasonId,
            EpisodeId = episodeId,
            _colorPalette = palette,
        };
}
