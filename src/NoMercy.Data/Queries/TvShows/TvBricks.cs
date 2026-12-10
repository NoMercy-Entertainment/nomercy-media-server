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
using NoMercy.Database.Models.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Data.Queries.TvShows;

/// <summary>Query bricks for shows. Which shows a library lists is <see cref="TvLibraryVisibility.ListedInLibrary"/>.</summary>
public static class TvBricks
{
    /// <summary>The <paramref name="count"/> newest shows of each library; the id breaks a tie.</summary>
    public static IQueryable<Tv> NewestPerLibrary(this IQueryable<Tv> shows, int count) =>
        shows.Where(tv =>
            shows.Count(newer =>
                newer.LibraryId == tv.LibraryId
                && (
                    newer.CreatedAt > tv.CreatedAt
                    || (newer.CreatedAt == tv.CreatedAt && newer.Id < tv.Id)
                )
            ) < count
        );

    /// <summary>
    /// The card of a show. With a <paramref name="language"/>, its translated title and
    /// overview when it has them; without one, the original.
    /// </summary>
    public static Expression<Func<Tv, TitleCardRow>> AsCardRow(string? language) =>
        tv => new TitleCardRow
        {
            Kind = MediaTypes.TvMediaType,
            Id = tv.Id,
            Title =
                tv.Translations.Where(t =>
                        t.Iso6391 == language && t.Title != null && t.Title != ""
                    )
                    .Select(t => t.Title)
                    .FirstOrDefault() ?? tv.Title,
            TitleSort = tv.TitleSort,
            Overview =
                tv.Translations.Where(t =>
                        t.Iso6391 == language && t.Overview != null && t.Overview != ""
                    )
                    .Select(t => t.Overview)
                    .FirstOrDefault() ?? tv.Overview,
            Poster = tv.Poster,
            Backdrop = tv.Backdrop,
            Logo = tv
                .Images.Where(i => i.Type == "logo" && i.Iso6391 == "en")
                .Select(i => i.FilePath)
                .FirstOrDefault(),
            ColorPalette = tv._colorPalette,
            // An episode counts when a file of its own, or a multi-episode file that spans it, can play.
            HaveItems = tv
                .Episodes.Where(e => e.SeasonNumber > 0)
                .Count(e =>
                    e.VideoFiles.Any(v => v.Folder != null)
                    || e.Tv.Episodes.Any(o =>
                        o.SeasonNumber == e.SeasonNumber
                        && o.VideoFiles.Any(w =>
                            w.Folder != null
                            && w.LastEpisodeNumber != null
                            && o.EpisodeNumber <= e.EpisodeNumber
                            && e.EpisodeNumber <= (w.LastEpisodeNumber ?? 0)
                        )
                    )
                ),
            NumberOfItems = tv.NumberOfEpisodes,
        };
}
