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
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Adds up the titles of a set: the years they span, how long they play, their rating and their genres.</summary>
internal static class TitleSetFactsRead
{
    private const int SecondsPerMinute = 60;

    public static async Task<TitleSetFacts> Read(
        MediaContext context,
        TitleSet set,
        RatingRules rules,
        bool averagesLength,
        bool listsKeywords,
        CancellationToken ct
    )
    {
        List<TitlePart> titles =
        [
            .. await Movies(context, set, rules).AsNoTracking().ToListAsync(ct),
            .. await Shows(context, set, rules).AsNoTracking().ToListAsync(ct),
        ];
        List<string?> episodes = await EpisodeDurations(set).ToListAsync(ct);
        List<int?> years = [.. titles.Select(title => title.Date?.Year)];

        int total =
            titles.Sum(title => title.Minutes) * SecondsPerMinute
            + episodes.Sum(duration => duration.ToSeconds());
        int shown = (averagesLength, AverageSeconds(titles)) switch
        {
            (true, > 0 and int average) => average,
            _ => total,
        };

        // As today's apps pick: any rating of the viewer's country goes before a fallback one.
        TitlePart? rated = titles
            .Where(title => !string.IsNullOrEmpty(title.Rating))
            .OrderByDescending(title => title.RatedHere)
            .ThenBy(title => title.Date ?? DateTime.MaxValue)
            .FirstOrDefault();

        return new(
            FirstYear: years.Min(),
            LastYear: years.Max(),
            DurationSeconds: total,
            AppSeconds: shown,
            Certification: rated?.Rating,
            IsRatedHere: rated?.RatedHere ?? false,
            Genres: await Genres(context, set, ct),
            Keywords: listsKeywords switch
            {
                true => await Keywords(context, set).AsNoTracking().ToListAsync(ct),
                false => [],
            }
        );
    }

    // As today's collection route counts a movie: its newest file, else its listed runtime.
    private static int AverageSeconds(List<TitlePart> titles) =>
        (int)
            titles
                .Select(title => title.File?.ToSeconds() ?? title.Minutes * SecondsPerMinute)
                .DefaultIfEmpty()
                .Average();

    private static IQueryable<TitlePart> Movies(
        MediaContext context,
        TitleSet set,
        RatingRules rules
    ) =>
        set.Movies.Select(movie => new TitlePart
        {
            Date = movie.ReleaseDate,
            Minutes = movie.Runtime ?? 0,
            File = movie
                .VideoFiles.OrderByDescending(file => file.Id)
                .Select(file => file.Duration)
                .FirstOrDefault(),
            RatedHere = context
                .CertificationMovie.Where(link => link.MovieId == movie.Id)
                .Select(link => link.Certification)
                .Any(rules.Own),
            Rating = context
                .CertificationMovie.Where(link => link.MovieId == movie.Id)
                .Select(link => link.Certification)
                .OrderBy(rules.Rank)
                .Select(rules.Text)
                .FirstOrDefault(),
        });

    // A show has no length of its own here: the set plays only the episodes it holds.
    private static IQueryable<TitlePart> Shows(
        MediaContext context,
        TitleSet set,
        RatingRules rules
    ) =>
        set.Shows.Select(show => new TitlePart
        {
            Date = show.FirstAirDate,
            RatedHere = context
                .CertificationTv.Where(link => link.TvId == show.Id)
                .Select(link => link.Certification)
                .Any(rules.Own),
            Rating = context
                .CertificationTv.Where(link => link.TvId == show.Id)
                .Select(link => link.Certification)
                .OrderBy(rules.Rank)
                .Select(rules.Text)
                .FirstOrDefault(),
        });

    // The length of the newest placed file, as today's page counts an episode; season 0 stays out.
    private static IQueryable<string?> EpisodeDurations(TitleSet set) =>
        set
            .Episodes.Where(episode => episode.SeasonNumber > 0)
            .Select(episode =>
                episode
                    .VideoFiles.Where(file => file.Folder != null)
                    .OrderByDescending(file => file.Id)
                    .Select(file => file.Duration)
                    .FirstOrDefault()
            );

    /// <summary>The genres of the first movie, then what each next title adds, the shows last, as today.</summary>
    private static async Task<List<HeadTag>> Genres(
        MediaContext context,
        TitleSet set,
        CancellationToken ct
    )
    {
        List<HeadTag> ofMovies = await TitleHeadLists.Listed(
            context
                .GenreMovie.Where(link => set.MovieIds.Contains(link.MovieId))
                .OrderBy(link => link.MovieId)
                .Select(link => new HeadTag(link.GenreId, link.Genre.Name, null)),
            ct
        );
        List<HeadTag> ofShows = await TitleHeadLists.Listed(
            context
                .GenreTv.Where(link => set.ShowIds.Contains(link.TvId))
                .OrderBy(link => link.TvId)
                .Select(link => new HeadTag(link.GenreId, link.Genre.Name, null)),
            ct
        );

        return [.. ofMovies.Concat(ofShows).DistinctBy(genre => genre.Id)];
    }

    private static IQueryable<HeadTag> Keywords(MediaContext context, TitleSet set)
    {
        IQueryable<int> movies = set.Movies.Select(movie => movie.Id);
        IQueryable<int> shows = set.Shows.Select(show => show.Id);
        IQueryable<int> ofMovies = context
            .KeywordMovie.Where(link => movies.Contains(link.MovieId))
            .Select(link => link.KeywordId);
        IQueryable<int> ofShows = context
            .KeywordTv.Where(link => shows.Contains(link.TvId))
            .Select(link => link.KeywordId);

        return context
            .Keywords.Where(keyword =>
                ofMovies.Contains(keyword.Id) || ofShows.Contains(keyword.Id)
            )
            .OrderBy(keyword => keyword.Name)
            .Select(keyword => new HeadTag(keyword.Id, keyword.Name, null));
    }

    private sealed class TitlePart
    {
        public DateTime? Date { get; init; }
        public string? File { get; init; }
        public int Minutes { get; init; }
        public string? Rating { get; init; }
        public bool RatedHere { get; init; }
    }
}
