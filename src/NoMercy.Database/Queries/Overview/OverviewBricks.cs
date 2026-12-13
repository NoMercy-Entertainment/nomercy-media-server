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

using System.Linq.Expressions;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Shared;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Overview;

/// <summary>The bricks of the overview rows: what is liked, what can play, and the card of each kind.</summary>
internal static class OverviewBricks
{
    public static readonly Expression<Func<SpecialItem, bool>> HasPlacedFile = item =>
        (item.Movie != null && item.Movie.VideoFiles.Any(v => v.Folder != null))
        || (item.Episode != null && item.Episode.VideoFiles.Any(v => v.Folder != null));

    // Today's favorites count an item with any file, placed or not.
    public static readonly Expression<Func<SpecialItem, bool>> HasAnyFile = item =>
        (item.Movie != null && item.Movie.VideoFiles.Any())
        || (item.Episode != null && item.Episode.VideoFiles.Any());

    public static IQueryable<Movie> LikedMovies(this MediaContext context, Guid userId) =>
        context
            .Movies.Where(movie => movie.MovieUser.Any(like => like.UserId == userId))
            .Playable();

    public static IQueryable<Tv> LikedShows(this MediaContext context, Guid userId) =>
        context.Tvs.Where(tv => tv.TvUser.Any(like => like.UserId == userId)).Playable();

    /// <summary>The cards of titles as overview cards; the card itself is the title card.</summary>
    public static IQueryable<OverviewCardRow> AsOverviewCards(
        this IQueryable<TitleCardRow> cards
    ) =>
        cards.Select(card => new OverviewCardRow
        {
            Kind = card.Kind,
            TitleId = card.Id,
            Title = card.Title,
            Overview = card.Overview,
            Poster = card.Poster,
            Backdrop = card.Backdrop,
            Logo = card.Logo,
            ColorPalette = card.ColorPalette,
            HaveItems = card.HaveItems,
            NumberOfItems = card.NumberOfItems,
        });

    /// <summary>The collections with a movie that can play.</summary>
    public static IQueryable<Collection> Playable(this IQueryable<Collection> collections) =>
        collections.Where(collection =>
            collection.CollectionMovies.Any(cm => cm.Movie.VideoFiles.Any(v => v.Folder != null))
        );

    /// <summary>The specials with an item that can play.</summary>
    public static IQueryable<Special> Playable(this IQueryable<Special> specials) =>
        specials.Where(special => special.Items.AsQueryable().Any(HasPlacedFile));

    /// <summary>The cards of specials; <paramref name="counted"/> says which items count as there.</summary>
    public static IQueryable<OverviewCardRow> AsCards(
        this IQueryable<Special> specials,
        Expression<Func<SpecialItem, bool>> counted
    ) =>
        specials.Select(special => new OverviewCardRow
        {
            Kind = MediaTypes.SpecialMediaType,
            SpecialId = special.Id,
            Title = special.Title ?? string.Empty,
            Overview = special.Overview,
            Poster = special.Poster,
            Backdrop = special.Backdrop,
            Logo = special.Logo,
            ColorPalette = special._colorPalette,
            HaveItems = special.Items.AsQueryable().Count(counted),
            NumberOfItems = special.Items.Count,
        });

    /// <summary>The cards of collections: the title in the language, else English, else the original.
    /// The page strips the " Collection" suffix.</summary>
    public static IQueryable<OverviewCardRow> AsCards(
        this IQueryable<Collection> collections,
        string? language
    ) =>
        collections.Select(
            ArtRules.WithCardLogo<Collection, OverviewCardRow>(
                collection => new OverviewCardRow
                {
                    Kind = MediaTypes.CollectionMediaType,
                    TitleId = collection.Id,
                    Title = collection
                        .Translations.Where(t => t.Iso6391 == language)
                        .Select(t => t.Title)
                        .FirstOrDefault()
                        ?? collection
                            .Translations.Where(t => t.Iso6391 == ArtRules.FallbackLanguage)
                            .Select(t => t.Title)
                            .FirstOrDefault()
                        ?? collection.Title,
                    Overview = collection
                        .Translations.Where(t =>
                            t.Iso6391 == language && t.Overview != null && t.Overview != ""
                        )
                        .Select(t => t.Overview)
                        .FirstOrDefault()
                        ?? collection.Overview,
                    Poster = collection.Poster,
                    Backdrop = collection.Backdrop,
                    ColorPalette = collection._colorPalette,
                    HaveItems = collection.CollectionMovies.Count(cm =>
                        cm.Movie.VideoFiles.Any(v => v.Folder != null)
                    ),
                    NumberOfItems = collection.CollectionMovies.Count,
                },
                collection => collection.Images
            )
        );
}
