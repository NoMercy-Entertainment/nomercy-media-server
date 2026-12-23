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

using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.Shared;
using NoMercy.Providers.TMDB.Models.TV;

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>What TMDB says about a movie or a show, under one set of names.</summary>
internal sealed record RemoteSource
{
    public required string Kind { get; init; }
    public required TmdbBase Details { get; init; }
    public required string Title { get; init; }
    public DateTime? Released { get; init; }
    public required int NumberOfItems { get; init; }
    public required TmdbImages Images { get; init; }
    public required TmdbCast[] Cast { get; init; }
    public required TmdbCrew[] Crew { get; init; }
    public required IEnumerable<TitleCardRow?> Recommendations { get; init; }
    public required IEnumerable<TitleCardRow?> Similar { get; init; }
    public int[] SeasonNumbers { get; init; } = [];

    // The facts that each kind keeps in fields of its own.
    public required TitleHeadFacts Facts { get; init; }
    public required TmdbGenre[] Genres { get; init; }
    public required TmdbKeyword[] Keywords { get; init; }
    public required TmdbProductionCompany[] Companies { get; init; }
    public required TmdbWatchProviders Providers { get; init; }

    public static RemoteSource Of(TmdbMovieAppends movie, string country) =>
        new()
        {
            Kind = MediaTypes.MovieMediaType,
            Details = movie,
            Title = movie.Title,
            Released = movie.ReleaseDate,
            NumberOfItems = 1,
            Images = movie.Images,
            Cast = movie.Credits.Cast,
            Crew = movie.Credits.Crew,
            Recommendations = movie.Recommendations.Results.Select(Card),
            Similar = movie.Similar.Results.Select(Card),
            Genres = movie.Genres,
            Keywords = movie.Keywords.Results,
            Companies = movie.ProductionCompanies,
            Providers = movie.WatchProviders,
            Facts = FactsOf(movie, country),
        };

    public static RemoteSource Of(TmdbTvShowAppends show, string country) =>
        new()
        {
            Kind = MediaTypes.TvMediaType,
            Details = show,
            Title = show.Name,
            Released = show.FirstAirDate,
            NumberOfItems = show.NumberOfEpisodes,
            Images = show.Images,
            Cast = show.Credits.Cast,
            Crew = show.Credits.Crew,
            Recommendations = show.Recommendations.Results.Select(row => Card(row, row.Adult)),
            Similar = show.Similar.Results.Select(row => Card(row, row.Adult)),
            SeasonNumbers =
            [
                .. show
                    .Seasons.Select(season => season.SeasonNumber)
                    .Where(number => number > 0)
                    .Order(),
            ],
            Genres = show.Genres,
            Keywords = show.Keywords.Results,
            Companies = show.ProductionCompanies,
            Providers = show.WatchProviders,
            Facts = FactsOf(show, country),
        };

    private static TitleHeadFacts FactsOf(TmdbMovieAppends movie, string country) =>
        new()
        {
            DurationSeconds = movie.Runtime * 60,
            Certification = RemoteRating.Of(
                movie.ReleaseDates.Results.SelectMany(result =>
                    result.ReleaseDates.Select(release => new RemoteRating(
                        result.Iso31661,
                        release.Certification
                    ))
                ),
                country
            ),
            ImdbId = movie.ImdbId,
            Videos =
            [
                .. movie.Videos.Results.Select(row =>
                    VideoOf(row.Key, row.Type, row.Name, row.Site)
                ),
            ],
        };

    private static HeadVideo VideoOf(string key, string type, string name, string site) =>
        new(Src: key, Type: type, Name: name, Site: site);

    private static TitleHeadFacts FactsOf(TmdbTvShowAppends show, string country) =>
        new()
        {
            DurationSeconds = LengthOf(show),
            Certification = RemoteRating.Of(
                show.ContentRatings.Results.Select(rating => new RemoteRating(
                    rating.Iso31661,
                    rating.Rating
                )),
                country
            ),
            ImdbId = show.ExternalIds.ImdbId,
            TvdbId = show.ExternalIds.TvdbId?.ToString(),
            Networks =
            [
                .. show.Networks.Select(row => new HeadTag(row.Id, row.Name, row.LogoPath)),
            ],
            Creators =
            [
                .. show.CreatedBy.Select(row => new HeadTag(row.Id, row.Name, row.ProfilePath)),
            ],
            Videos =
            [
                .. show.Videos.Results.Select(row =>
                    VideoOf(row.Key, row.Type, row.Name, row.Site)
                ),
            ],
        };

    // A show is as long as all its episodes together, as a held show is.
    private static int LengthOf(TmdbTvShowAppends show) =>
        show.EpisodeRunTime switch
        {
            { Length: > 0 } minutes => (int)(minutes.Average() * show.NumberOfEpisodes) * 60,
            _ => 0,
        };

    private static TitleCardRow? Card(TmdbMovie movie) =>
        Card(
            MediaTypes.MovieMediaType,
            movie,
            movie.Title,
            movie.Title.TitleSort(movie.ReleaseDate),
            movie.Adult
        );

    private static TitleCardRow? Card(TmdbTvShow show, bool adult) =>
        Card(
            MediaTypes.TvMediaType,
            show,
            show.Name,
            show.Name.TitleSort(show.FirstAirDate),
            adult
        );

    // A related row shows no adult title and no title without a poster.
    private static TitleCardRow? Card(
        string kind,
        TmdbBase details,
        string title,
        string titleSort,
        bool adult
    ) =>
        (adult, string.IsNullOrEmpty(details.PosterPath)) switch
        {
            (false, false) => new TitleCardRow
            {
                Kind = kind,
                Id = details.Id,
                Title = title,
                TitleSort = titleSort,
                Poster = details.PosterPath,
                Backdrop = details.BackdropPath,
                HaveItems = 0,
                NumberOfItems = 0,
            },
            _ => null,
        };
}
