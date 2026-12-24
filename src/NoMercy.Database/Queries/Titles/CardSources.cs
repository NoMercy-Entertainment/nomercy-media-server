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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>What each kind of title gives the one card: its own table named once, so every place that draws a card reads the same fields.</summary>
internal static class CardSources
{
    public static readonly Expression<Func<Movie, TitleSource>> Movie = movie => new TitleSource
    {
        Kind = MediaTypes.MovieMediaType,
        Id = movie.Id,
        Title = movie.Title,
        TitleSort = movie.TitleSort,
        Overview = movie.Overview,
        Translations = movie.Translations,
        Images = movie.Images,
        Poster = movie.Poster,
        Backdrop = movie.Backdrop,
        Palette = movie._colorPalette,
        HaveItems = movie.VideoFiles.Count(file => file.Folder != null),
        NumberOfItems = 1,
        LibraryId = movie.LibraryId,
        CreatedAt = movie.CreatedAt,
    };

    public static readonly Expression<Func<Tv, TitleSource>> Show = show => new TitleSource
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
    };

    public static readonly Expression<Func<Episode, TitleSource>> Episode =
        episode => new TitleSource
        {
            Kind = MediaTypes.EpisodeMediaType,
            Id = episode.Id,
            Title = episode.Title ?? string.Empty,
            TitleSort = episode.Title ?? string.Empty,
            Overview = episode.Overview,
            Translations = episode.Translations,
            Images = episode.Images,
            Poster = null,
            Backdrop = episode.Still,
            Palette = episode._colorPalette,
            HaveItems = episode.VideoFiles.Count(file => file.Folder != null),
            NumberOfItems = 1,
            LibraryId = episode.Tv.LibraryId,
            CreatedAt = episode.CreatedAt,
        };

    public static readonly Expression<Func<Collection, TitleSource>> Collection =
        collection => new TitleSource
        {
            Kind = MediaTypes.CollectionMediaType,
            Id = collection.Id,
            Title = collection.Title,
            TitleSort = collection.TitleSort ?? collection.Title,
            Overview = collection.Overview,
            Translations = collection.Translations,
            Images = collection.Images,
            Poster = collection.Poster,
            Backdrop = collection.Backdrop,
            Palette = collection._colorPalette,
            HaveItems = collection.CollectionMovies.Count(link =>
                link.Movie.VideoFiles.Any(file => file.Folder != null)
            ),
            NumberOfItems = collection.CollectionMovies.Count,
            LibraryId = collection.LibraryId,
            CreatedAt = collection.CreatedAt,
        };
}
