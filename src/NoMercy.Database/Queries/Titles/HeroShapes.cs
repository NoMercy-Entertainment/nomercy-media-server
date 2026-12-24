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

namespace NoMercy.Database.Queries.Titles;

/// <summary>The scalar facts of one movie or show, read as a query so a bigger query can join it.</summary>
internal static class HeroShapes
{
    // The rating is the first of the country, then of the US, by the order of the stored ratings.
    public static IQueryable<MovieScalar> MovieScalars(
        MediaContext context,
        Guid userId,
        int id,
        string country
    ) => MovieRows(context, userId, id, new RatingRules(country));

    public static IQueryable<ShowScalar> ShowScalars(
        MediaContext context,
        Guid userId,
        int id,
        string country
    ) => ShowRows(context, userId, id, new RatingRules(country));

    private static IQueryable<MovieScalar> MovieRows(
        MediaContext context,
        Guid userId,
        int id,
        RatingRules rules
    ) =>
        context
            .Movies.Where(row => row.Id == id)
            .Select(row => new MovieScalar
            {
                Id = row.Id,
                Date = row.ReleaseDate,
                StoredMinutes = row.Duration,
                Vote = row.VoteAverage,
                Imdb = row.ImdbId,
                FileCount = row.VideoFiles.Count,
                Durations = string.Join(
                    MovieScalar.Divider,
                    row.VideoFiles.Select(file => file.Duration ?? "")
                ),
                Watched = row.VideoFiles.Any(file =>
                    file.UserData.Any(data => data.UserId == userId && data.Time > 0)
                ),
                Favorite = row.MovieUser.Any(user => user.UserId == userId),
                Rating = context
                    .CertificationMovie.Where(link => link.MovieId == row.Id)
                    .Select(link => link.Certification)
                    .OrderBy(rules.Rank)
                    .Select(rules.Text)
                    .FirstOrDefault(),
            });

    private static IQueryable<ShowScalar> ShowRows(
        MediaContext context,
        Guid userId,
        int id,
        RatingRules rules
    ) =>
        context
            .Tvs.Where(row => row.Id == id)
            .Select(row => new ShowScalar
            {
                Id = row.Id,
                Date = row.FirstAirDate,
                Vote = row.VoteAverage,
                Imdb = row.ImdbId,
                Tvdb = row.TvdbId,
                Episodes = row.NumberOfEpisodes,
                FileCount = row
                    .Episodes.Where(episode => episode.EpisodeNumber > 0)
                    .SelectMany(episode => episode.VideoFiles)
                    .Count(),
                Durations = string.Join(
                    MovieScalar.Divider,
                    row.Episodes.Where(episode => episode.EpisodeNumber > 0)
                        .SelectMany(episode => episode.VideoFiles)
                        .Select(file => file.Duration ?? "")
                ),
                Watched = row.Episodes.Any(episode =>
                    episode.VideoFiles.Any(file =>
                        file.UserData.Any(data => data.UserId == userId && data.Time > 0)
                    )
                ),
                Favorite = row.TvUser.Any(user => user.UserId == userId),
                Rating = context
                    .CertificationTv.Where(link => link.TvId == row.Id)
                    .Select(link => link.Certification)
                    .OrderBy(rules.Rank)
                    .Select(rules.Text)
                    .FirstOrDefault(),
            });
}
