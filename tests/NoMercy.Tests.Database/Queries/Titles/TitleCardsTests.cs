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
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Titles;

[Trait("Category", "Budget")]
public sealed class TitleCardsTests : IDisposable
{
    private const int FilmId = 5001;
    private const int ShowId = 6001;

    private readonly BudgetDatabase _database = new(movies: 0, shows: 0, extra: Seed);

    public void Dispose() => _database.Dispose();

    // Film 5001 has four logos: an English one with no vote stored first, an English one with a low
    // vote, an English one with a high vote and a Dutch one with the highest vote of all.
    // Show 6001 has season 1 with episodes 1 to 3, a season 2 episode and a special.
    // Episode 1 holds a file for episodes 1 and 2; the special has a file of its own.
    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FilmId, "Made Up Film", BudgetDatabase.FilmsId);
        context.Images.AddRange(
            Logo(910, FilmId, "en", 4.0, "/logo-low.png"),
            Logo(911, FilmId, "en", 8.5, "/logo-high.png"),
            Logo(912, FilmId, "nl", 9.9, "/logo-dutch.png")
        );

        context.Tvs.Add(
            new()
            {
                Id = ShowId,
                Title = "Made Up Show",
                TitleSort = "made up show",
                LibraryId = BudgetDatabase.FilmsId,
                NumberOfEpisodes = 5,
            }
        );
        context.Episodes.AddRange(
            AnEpisode(60010, 1, 1),
            AnEpisode(60011, 1, 2),
            AnEpisode(60012, 1, 3),
            AnEpisode(60020, 2, 1),
            AnEpisode(60000, 0, 1)
        );
        context.VideoFiles.AddRange(AFile(60010, lastEpisode: 2), AFile(60000, lastEpisode: null));
    }

    private static Image Logo(int id, int movieId, string language, double vote, string path) =>
        new()
        {
            Id = id,
            MovieId = movieId,
            Type = "logo",
            Iso6391 = language,
            VoteAverage = vote,
            FilePath = path,
        };

    private static Episode AnEpisode(int id, int season, int number) =>
        new()
        {
            Id = id,
            TvId = ShowId,
            SeasonNumber = season,
            EpisodeNumber = number,
            Title = $"Episode {id}",
        };

    private static VideoFile AFile(int episodeId, int? lastEpisode) =>
        new()
        {
            Id = Ulid.NewUlid(),
            EpisodeId = episodeId,
            LastEpisodeNumber = lastEpisode,
            Folder = "/s",
            HostFolder = "/s",
            Filename = $"e-{episodeId}.mkv",
            Languages = "en",
            Quality = "1080p",
            Share = "s",
        };

    [Fact]
    public async Task AsCardRow_TwoEnglishLogos_TakesTheHigherVotedEnglishOne()
    {
        await using MediaContext context = _database.CreateDbContext();

        TitleCardRow card = await context
            .Movies.Where(movie => movie.Id == FilmId)
            .AsCardRow("en")
            .SingleAsync();

        card.Logo.Should().Be("/logo-high.png");
    }

    [Fact]
    public async Task AsCardRow_AFileSpanningTwoEpisodes_CountsBothAndNothingOutsideTheSeason()
    {
        await using MediaContext context = _database.CreateDbContext();

        TitleCardRow card = await context
            .Tvs.Where(show => show.Id == ShowId)
            .AsCardRow("en")
            .SingleAsync();

        card.HaveItems.Should().Be(2);
    }
}
