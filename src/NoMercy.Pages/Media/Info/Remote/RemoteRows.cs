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

using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.TMDB.Models.Shared;

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>Turns what TMDB says about a title into the rows a held title has, in the same order.</summary>
internal static class RemoteRows
{
    private const string WriterJob = "Writer";
    private const string DirectorJob = "Director";
    private const string TrailerType = "Trailer";
    private const string English = "en";

    public static RemoteTitle From(RemoteSource source, string country) =>
        new()
        {
            Hero = HeroOf(source, country),
            Cast = CastOf(source.Cast).EachOnce(PersonRows.NoLimit),
            Crew = CrewOf(source.Crew).EachOnce(PersonRows.NoLimit),
            WriterAndDirector =
            [
                .. FirstWith(source.Crew, WriterJob)
                    .Concat(FirstWith(source.Crew, DirectorJob))
                    .DistinctBy(person => person.Id),
            ],
            Posters = PicturesOf(source.Images.Posters),
            Backdrops = PicturesOf(source.Images.Backdrops),
            Recommendations = [.. source.Recommendations.OfType<TitleCardRow>()],
            Similar = [.. source.Similar.OfType<TitleCardRow>()],
            SeasonNumbers = source.SeasonNumbers,
        };

    // Nothing of the viewer's own is known for a title the server does not hold, and it cannot play.
    private static InfoHeroRow HeroOf(RemoteSource source, string country) =>
        new(
            CardOf(source),
            FactsOf(source).InCountry(country),
            OnWatchList: false,
            Watched: false,
            Available: false,
            Lists: [],
            NextUp: null,
            Backdrop: null
        );

    private static TitleCardRow CardOf(RemoteSource source) =>
        new()
        {
            Kind = source.Kind,
            Id = source.Details.Id,
            Title = source.Title,
            TitleSort = source.Title.TitleSort(source.Released),
            Overview = source.Details.Overview,
            Poster = source.Details.PosterPath,
            Backdrop = source.Details.BackdropPath,
            Logo = Ranked(source.Images.Logos)
                .FirstOrDefault(logo => logo.Iso6391 == English)
                ?.FilePath,
            HaveItems = 0,
            NumberOfItems = source.NumberOfItems,
        };

    private static TitleHeadFacts FactsOf(RemoteSource source) =>
        source.Facts with
        {
            Year = source.Released?.Year ?? 0,
            VoteAverage = source.Details.VoteAverage,
            Genres = Listed(source.Genres.Select(genre => TagOf(genre.Id, genre.Name))),
            Keywords = Listed(source.Keywords.Select(word => TagOf(word.Id, word.Name))),
            Companies = Listed(
                source.Companies.Select(company => new HeadTag(
                    company.Id,
                    company.Name,
                    company.LogoPath
                ))
            ),
            Networks = Listed(source.Facts.Networks),
            Creators = Listed(source.Facts.Creators),
            Writers = [.. FirstWith(source.Crew, WriterJob).Select(PersonTag)],
            Directors = [.. FirstWith(source.Crew, DirectorJob).Select(PersonTag)],
            Videos = [.. source.Facts.Videos.Where(video => video.Type == TrailerType)],
            Providers = ProvidersOf(source.Providers),
        };

    private static HeadTag? TagOf(int id, string? name) =>
        name switch
        {
            null or "" => null,
            _ => new HeadTag(id, name, Image: null),
        };

    private static HeadTag PersonTag(PersonRow person) =>
        new(person.Id, person.Name, person.Profile);

    private static List<HeadTag> Listed(IEnumerable<HeadTag?> tags) =>
        [.. tags.OfType<HeadTag>().OrderBy(tag => tag.Id)];

    private static IEnumerable<PersonRow> CastOf(TmdbCast[] cast) =>
        cast.Where(person => !string.IsNullOrEmpty(person.Name))
            .OrderBy(person => person.Order ?? int.MaxValue)
            .ThenBy(person => person.Name, StringComparer.Ordinal)
            .Select(person =>
                RowOf(person.Id, person.Name, person.ProfilePath, person.Character) with
                {
                    Order = person.Order,
                }
            );

    private static IEnumerable<PersonRow> CrewOf(IEnumerable<TmdbCrew> crew) =>
        crew.OrderBy(person => person.Order ?? int.MaxValue)
            .ThenBy(person => person.Name, StringComparer.Ordinal)
            .Select(person =>
                RowOf(person.Id, person.Name, person.ProfilePath, person.Job) with
                {
                    Order = person.Order,
                }
            );

    private static PersonRow RowOf(int id, string? name, string? profile, string? credit) =>
        new(id, name ?? string.Empty, profile, ColorPalette: null, Credit: credit);

    private static IEnumerable<PersonRow> FirstWith(TmdbCrew[] crew, string job) =>
        CrewOf(crew.Where(person => person.Job == job).Take(1));

    private static IOrderedEnumerable<TmdbImage> Ranked(TmdbImage[] images) =>
        images.OrderByDescending(image => image.VoteAverage);

    // The pictures that read in English or in no language, as a held title shows them.
    private static List<TitlePicture> PicturesOf(TmdbImage[] images) =>
        [
            .. Ranked(images)
                .Where(image => image.Iso6391 is English or null)
                .Select(image => new TitlePicture(image.FilePath, ColorPalette: null)),
        ];

    private static List<HeadProvider> ProvidersOf(TmdbWatchProviders providers) =>
        [
            .. TmdbWatchProviders
                .ExtractProviders(providers.TmdbWatchProviderResults)
                .OrderByDescending(offer => offer.Provider.DisplayPriority)
                .ThenBy(offer => offer.Provider.ProviderId)
                .Select(offer => new HeadProvider(
                    ProviderId: offer.Provider.ProviderId,
                    Name: offer.Provider.ProviderName,
                    Type: offer.ProviderType,
                    CountryCode: offer.CountryCode,
                    Logo: offer.Provider.LogoPath,
                    Link: offer.Link
                )),
        ];
}
