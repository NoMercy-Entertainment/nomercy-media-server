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

using NoMercy.NmSystem.Domain;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.TV;

namespace NoMercy.MediaProcessing.Files;

/// <summary>Picks the show or movie a file name means from TMDB's search results. Every
/// path that turns a name into a title goes through here, so they all agree.</summary>
public static class TmdbTitlePicker
{
    private const int AnimationGenre = 16;

    /// <summary>How many results are asked for their other names.</summary>
    private const int ResultsWithOtherNames = 5;

    public static Task<TmdbTvShow?> PickShowAsync(
        IReadOnlyList<TmdbTvShow> results,
        string title,
        string? year,
        string libraryType
    )
    {
        List<Func<TmdbTvShow, bool>> tieBreakers = [show => HasStarted(show.FirstAirDate)];
        if (libraryType == MediaTypes.AnimeMediaType)
            tieBreakers.Insert(0, show => show.GenreIds.Contains(AnimationGenre));

        return PickAsync(
            results,
            show => [show.Name, show.OriginalName],
            OtherNamesAsync,
            show => show.FirstAirDate,
            tieBreakers,
            title,
            year
        );
    }

    public static Task<TmdbMovie?> PickMovieAsync(
        IReadOnlyList<TmdbMovie> results,
        string title,
        string? year
    ) =>
        PickAsync(
            results,
            movie => [movie.Title, movie.OriginalTitle],
            OtherNamesAsync,
            movie => movie.ReleaseDate,
            [movie => HasStarted(movie.ReleaseDate)],
            title,
            year
        );

    private static async Task<T?> PickAsync<T>(
        IReadOnlyList<T> results,
        Func<T, IReadOnlyList<string?>> ownNames,
        Func<T, Task<IEnumerable<string?>>> otherNamesAsync,
        Func<T, DateTime?> date,
        IReadOnlyList<Func<T, bool>> tieBreakers,
        string title,
        string? year
    )
        where T : class
    {
        T? picked = TitleMatchScorer.PickBest(results, ownNames, date, title, year, tieBreakers);
        if (picked is not null)
            return picked;

        // A release often carries a name TMDB lists only as an alternative, like the
        // Japanese name in Latin letters.
        Dictionary<T, IEnumerable<string?>> allNames = [];
        foreach (T result in results.Take(ResultsWithOtherNames))
            allNames[result] = ownNames(result).Concat(await otherNamesAsync(result));

        return TitleMatchScorer.PickBest(
            results,
            result => allNames.GetValueOrDefault(result) ?? ownNames(result),
            date,
            title,
            year,
            tieBreakers
        );
    }

    private static async Task<IEnumerable<string?>> OtherNamesAsync(TmdbTvShow show)
    {
        using TmdbTvClient client = new(show.Id);
        TmdbTvAlternativeTitles? found = await client.AlternativeTitles(priority: true);
        return found?.Results.Select(other => other.Title) ?? [];
    }

    private static async Task<IEnumerable<string?>> OtherNamesAsync(TmdbMovie movie)
    {
        using TmdbMovieClient client = new(movie.Id);
        TmdbMovieAlternativeTitles? found = await client.AlternativeTitles(priority: true);
        return found?.Results.Select(other => other.Title) ?? [];
    }

    /// <summary>A file exists, so a title that is only announced is the wrong twin.</summary>
    private static bool HasStarted(DateTime? date) =>
        date is { } start && start.Date <= DateTime.UtcNow.Date;
}
