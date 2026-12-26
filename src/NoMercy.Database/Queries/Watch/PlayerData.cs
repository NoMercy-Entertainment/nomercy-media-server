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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Viewers;

namespace NoMercy.Database.Queries.Watch;

/// <summary>Reads the entities today's item reader needs, for the asked items and their files only.</summary>
/// <param name="ListArt">Collections and specials: the best voted logo and the ratings by id.</param>
internal sealed record PlayerData(
    Viewer Viewer,
    List<Ulid> FileIds,
    string? PlaylistType,
    bool ListArt
)
{
    public Task<Dictionary<int, Movie>> Movies(
        MediaContext context,
        List<int> ids,
        CancellationToken ct
    )
    {
        IQueryable<Movie> movies = context
            .Movies.AsNoTracking()
            .Where(movie => ids.Contains(movie.Id))
            .WithTranslations(Viewer.Language)
            .WithFiles(FileIds, Viewer.UserId, PlaylistType);
        RatingRules ratings = new(Viewer.Country);
        movies = ListArt switch
        {
            true => ratings.LoadById(movies.WithBestLogo()),
            false => ratings.Load(movies.WithEnglishWideLogos()),
        };

        return movies.ToDictionaryAsync(movie => movie.Id, ct);
    }

    public Task<Dictionary<int, Episode>> Episodes(
        MediaContext context,
        List<int> ids,
        CancellationToken ct
    )
    {
        IQueryable<Episode> episodes = context
            .Episodes.AsNoTracking()
            .Where(episode => ids.Contains(episode.Id))
            .WithSeason()
            .WithTranslations(Viewer.Language)
            .WithFiles(FileIds, Viewer.UserId, PlaylistType);
        RatingRules ratings = new(Viewer.Country);
        episodes = ListArt switch
        {
            true => ratings.LoadById(episodes.WithBestShowLogo()),
            false => ratings.Load(episodes.WithEnglishWideShowLogos()),
        };

        return episodes.ToDictionaryAsync(episode => episode.Id, ct);
    }
}
