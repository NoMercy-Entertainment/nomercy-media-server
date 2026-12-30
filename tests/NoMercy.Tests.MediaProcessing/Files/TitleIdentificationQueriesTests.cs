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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Imports;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Files;

public sealed class TitleIdentificationQueriesTests
{
    private const int ShowId = 42;

    [Fact]
    public async Task Air_date_resolution_chooses_the_first_numbered_match_for_the_title()
    {
        DateTime aired = new(2025, 3, 10, 23, 30, 0, DateTimeKind.Utc);
        using InMemoryMedia media = new(
            EpisodeOn(10, ShowId, 2, aired),
            EpisodeOn(20, ShowId, 1, aired),
            EpisodeOn(30, ShowId, 1, aired.AddDays(-1)),
            EpisodeOn(40, 43, 1, aired)
        );
        await using MediaContext context = media.CreateDbContext();

        Episode? match = await TitleIdentificationQueries.FindAiredEpisodeAsync(
            context,
            ShowId,
            DateOnly.FromDateTime(aired)
        );

        Assert.NotNull(match);
        match.Id.Should().Be(20);
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task Numbered_fallback_excludes_specials_and_keeps_number_order()
    {
        DateTime aired = new(2025, 3, 10, 0, 0, 0, DateTimeKind.Utc);
        using InMemoryMedia media = new(
            EpisodeOn(10, ShowId, 2, aired),
            EpisodeOn(20, ShowId, 1, aired),
            EpisodeOn(30, ShowId, 0, aired)
        );
        await using MediaContext context = media.CreateDbContext();

        List<Episode> episodes = TitleIdentificationQueries.ListNumberedEpisodes(context, ShowId);

        episodes.Select(episode => episode.Id).Should().Equal(20, 10);
        context.ChangeTracker.Entries<Episode>().Should().HaveCount(2);
    }

    [Fact]
    public async Task Import_saves_a_new_episode_on_the_same_context_as_its_season()
    {
        Season season = new()
        {
            Id = 11,
            TvId = ShowId,
            SeasonNumber = 1,
        };
        using InMemoryMedia media = new(season);
        await using MediaContext context = media.CreateDbContext();
        Season? found = await TitleIdentificationQueries.FindSeasonAsync(context, ShowId, 1);
        Assert.NotNull(found);
        Episode episode = new()
        {
            Id = 12,
            TvId = ShowId,
            SeasonId = found.Id,
            SeasonNumber = 1,
            EpisodeNumber = 2,
        };

        await EpisodeImportEdits.SaveAddedEpisodeAsync(context, episode);

        Episode? stored = await TitleIdentificationQueries.FindEpisodeAsync(
            context: context,
            showId: ShowId,
            season: 1,
            number: 2
        );
        Assert.NotNull(stored);
        stored.SeasonId.Should().Be(season.Id);
        context.Entry(episode).State.Should().Be(EntityState.Unchanged);
    }

    private static Episode EpisodeOn(int id, int showId, int season, DateTime date) =>
        new()
        {
            Id = id,
            TvId = showId,
            SeasonNumber = season,
            EpisodeNumber = 2,
            AirDate = date,
        };
}
