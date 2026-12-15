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
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The facts of a movie or show head. Null for a title the user cannot see.</summary>
public sealed class TitleHeadQueries(ViewerContexts contexts)
{
    public async Task<TitleHeadFacts?> Facts(string kind, int id, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await FactsOn(context, contexts.Viewer, kind, id, ct);
    }

    /// <summary>The same facts on a context the caller already holds, so one page read shares it.</summary>
    internal static async Task<TitleHeadFacts?> FactsOn(
        MediaContext context,
        Viewer viewer,
        string kind,
        int id,
        CancellationToken ct
    )
    {
        bool isShow = kind == MediaTypes.TvMediaType;
        Guid userId = viewer.UserId;

        TitleHeadFacts? own = isShow switch
        {
            true => await ShowScalars(context, userId, id, ct),
            false => await MovieScalars(context, userId, id, ct),
        };

        return own switch
        {
            null => null,
            _ => await WithLists(context, own, isShow, id, viewer.Country, ct),
        };
    }

    private static async Task<TitleHeadFacts> WithLists(
        MediaContext context,
        TitleHeadFacts own,
        bool isShow,
        int id,
        string country,
        CancellationToken ct
    ) =>
        own with
        {
            Certification = await TitleHeadLists.Certification(context, isShow, id, country, ct),
            Genres = await TitleHeadLists.Listed(TitleHeadLists.Genres(context, isShow, id), ct),
            Keywords = await TitleHeadLists.Listed(
                TitleHeadLists.Keywords(context, isShow, id),
                ct
            ),
            Companies = await TitleHeadLists.Listed(
                TitleHeadLists.Companies(context, isShow, id),
                ct
            ),
            Networks = isShow switch
            {
                true => await TitleHeadLists.Listed(TitleHeadLists.Networks(context, id), ct),
                false => [],
            },
            Creators = isShow switch
            {
                true => await TitleHeadLists.Listed(TitleHeadLists.Creators(context, id), ct),
                false => [],
            },
            Writers = await TitleHeadLists.CrewOf(context, isShow, id, "Writer", ct),
            Directors = await TitleHeadLists.CrewOf(context, isShow, id, "Director", ct),
            Videos = await TitleHeadLists.Videos(context, isShow, id, ct),
            Backdrops = await TitleHeadLists.Backdrops(context, isShow, id, ct),
            Providers = await TitleHeadLists.Providers(context, isShow, id, ct),
        };

    private static async Task<TitleHeadFacts?> MovieScalars(
        MediaContext context,
        Guid userId,
        int id,
        CancellationToken ct
    )
    {
        MovieScalar? movie = await context
            .Movies.Where(row => row.Id == id)
            .Select(row => new MovieScalar
            {
                Date = row.ReleaseDate,
                Stored = row.Duration,
                Vote = row.VoteAverage,
                Imdb = row.ImdbId,
                Files = row.VideoFiles.Select(file => file.Duration).ToList(),
                Watched = row.VideoFiles.Any(file =>
                    file.UserData.Any(data => data.UserId == userId && data.Time > 0)
                ),
                Favorite = row.MovieUser.Any(user => user.UserId == userId),
            })
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        return movie?.ToFacts();
    }

    private static async Task<TitleHeadFacts?> ShowScalars(
        MediaContext context,
        Guid userId,
        int id,
        CancellationToken ct
    )
    {
        ShowScalar? show = await context
            .Tvs.Where(row => row.Id == id)
            .Select(row => new ShowScalar
            {
                Date = row.FirstAirDate,
                Vote = row.VoteAverage,
                Imdb = row.ImdbId,
                Tvdb = row.TvdbId,
                Episodes = row.NumberOfEpisodes,
                Files = row
                    .Episodes.Where(episode => episode.EpisodeNumber > 0)
                    .SelectMany(episode => episode.VideoFiles.Select(file => file.Duration))
                    .ToList(),
                Watched = row.Episodes.Any(episode =>
                    episode.VideoFiles.Any(file =>
                        file.UserData.Any(data => data.UserId == userId && data.Time > 0)
                    )
                ),
                Favorite = row.TvUser.Any(user => user.UserId == userId),
            })
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        return show?.ToFacts();
    }

    private class MovieScalar
    {
        public DateTime? Date { get; init; }
        public int? Stored { get; init; }
        public double? Vote { get; init; }
        public string? Imdb { get; init; }
        public List<string?> Files { get; init; } = [];
        public bool Watched { get; init; }
        public bool Favorite { get; init; }

        // One file averages its length; with none the stored length stands.
        public TitleHeadFacts ToFacts() =>
            new()
            {
                Year = Date.ParseYear(),
                DurationSeconds = Files.Count switch
                {
                    0 => Stored ?? 0,
                    _ => (int)Files.Average(duration => duration.ToSeconds()),
                },
                VoteAverage = Vote ?? 0,
                ImdbId = Imdb,
                Watched = Watched,
                Favorite = Favorite,
            };
    }

    private sealed class ShowScalar : MovieScalar
    {
        public int? Tvdb { get; init; }
        public int Episodes { get; init; }

        // A show is as long as all its episode files together.
        public new TitleHeadFacts ToFacts() =>
            base.ToFacts() with
            {
                Year = Date.ParseYear(),
                DurationSeconds = Files.Sum(duration => duration.ToSeconds()),
                TvdbId = Tvdb?.ToString(),
                EpisodeCount = Episodes,
            };
    }
}
