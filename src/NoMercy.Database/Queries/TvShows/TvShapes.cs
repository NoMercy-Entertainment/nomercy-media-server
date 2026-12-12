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

using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.TvShows;

public static class TvShapes
{
    /// <summary>The shows as cards, as the last brick of a chain.</summary>
    public static IQueryable<TitleCardRow> AsCardRow(this IQueryable<Tv> shows, string? language) =>
        shows.AsSource().AsCardRow(language);

    /// <summary>The shows as cards with their library and added time, as the last brick of a chain.</summary>
    public static IQueryable<TitleCardRow> AsPlacedCardRow(
        this IQueryable<Tv> shows,
        string? language
    ) => shows.AsSource().AsPlacedCardRow(language);

    internal static IQueryable<TitleSource> AsSource(this IQueryable<Tv> shows) =>
        shows.Select(show => new TitleSource
        {
            Kind = MediaTypes.TvMediaType,
            Id = show.Id,
            Title = show.Title,
            TitleSort = show.TitleSort,
            Overview = show.Overview,
            Translations = show.Translations,
            Images = show.Images,
            Poster = show.Poster,
            Backdrop = show.Backdrop,
            Palette = show._colorPalette,
            HaveItems = show.Episodes.AsQueryable().Count(EpisodeBricks.CanPlay),
            NumberOfItems = show.NumberOfEpisodes,
            LibraryId = show.LibraryId,
            CreatedAt = show.CreatedAt,
        });
}
