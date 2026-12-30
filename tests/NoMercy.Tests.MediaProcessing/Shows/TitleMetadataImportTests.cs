// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Imports;
using NoMercy.Database.Queries.Recommendations;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Shows;

public sealed class TitleMetadataImportTests
{
    private const int Owner = 42;
    private const int Related = 53;
    private const string Revised = "Revised title";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Related_title_upserts_update_the_existing_owner_row(bool show)
    {
        Similar similar = new() { MediaId = Related, Title = "Example similar" };
        Recommendation recommendation = new()
        {
            MediaId = Related,
            Title = "Example recommendation",
        };
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        await StoreRelatedAsync(context, show, similar, recommendation);

        similar.Title = Revised;
        recommendation.Title = Revised;
        await StoreRelatedAsync(context, show, similar, recommendation);

        (await context.Similar.AsNoTracking().SingleAsync()).Title.Should().Be(Revised);
        (await context.Recommendations.AsNoTracking().SingleAsync()).Title.Should().Be(Revised);
    }

    private static async Task StoreRelatedAsync(
        MediaContext context,
        bool show,
        Similar similar,
        Recommendation recommendation
    )
    {
        if (show)
        {
            similar.TvFromId = Owner;
            recommendation.TvFromId = Owner;
            await RelatedTitleImportEdits.StoreShowSimilarAsync(context, [similar]);
            await RelatedTitleImportEdits.StoreShowRecommendationsAsync(context, [recommendation]);
            return;
        }

        similar.MovieFromId = Owner;
        recommendation.MovieFromId = Owner;
        await RelatedTitleImportEdits.StoreMovieSimilarAsync(context, [similar]);
        await RelatedTitleImportEdits.StoreMovieRecommendationsAsync(context, [recommendation]);
    }

    private static Translation EnglishTitle(string title) =>
        new()
        {
            MovieId = Owner,
            Iso6391 = "en",
            Iso31661 = "US",
            Title = title,
        };

    [Fact]
    public async Task Movie_translations_skip_empty_rows_and_preserve_an_existing_show_owner()
    {
        Translation original = EnglishTitle("Example");
        original.TvId = Owner;
        using InMemoryMedia media = new(original);
        await using MediaContext context = media.CreateDbContext();

        await ImportedTranslationEdits.StoreMovieAsync(
            context,
            [
                EnglishTitle(Revised),
                new()
                {
                    MovieId = Owner,
                    Iso6391 = "fr",
                    Iso31661 = "FR",
                    Title = "",
                    Overview = "",
                },
            ]
        );

        Translation stored = await context.Translations.AsNoTracking().SingleAsync();
        stored.Title.Should().Be(Revised);
        stored.TvId.Should().Be(Owner);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Artwork_and_video_refresh_use_the_title_owner_as_the_conflict_key(bool show)
    {
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        Image image = new() { FilePath = "/test.jpg", Type = "poster" };
        Media video = new()
        {
            Id = Ulid.NewUlid(),
            Src = "example",
            Type = "Trailer",
        };

        await StoreArtworkAsync(context, show, image, video);
        image.Width = 800;
        video.Name = Revised;
        await StoreArtworkAsync(context, show, image, video);

        (await context.Images.AsNoTracking().SingleAsync()).Width.Should().Be(800);
        (await context.Medias.AsNoTracking().SingleAsync()).Name.Should().Be(Revised);
    }

    private static async Task StoreArtworkAsync(
        MediaContext context,
        bool show,
        Image image,
        Media video
    )
    {
        if (show)
        {
            image.TvId = Owner;
            video.TvId = Owner;
            await ImportedTitleArtworkEdits.StoreShowImagesAsync(context, [image]);
            await ImportedTitleArtworkEdits.StoreShowVideosAsync(context, [video]);
            return;
        }

        image.MovieId = Owner;
        video.MovieId = Owner;
        await ImportedTitleArtworkEdits.StoreMovieImagesAsync(context, [image]);
        await ImportedTitleArtworkEdits.StoreMovieVideosAsync(context, [video]);
    }
}
