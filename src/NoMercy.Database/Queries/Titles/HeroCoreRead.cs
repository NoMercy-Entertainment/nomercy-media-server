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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Reads the <see cref="HeroCore"/> of a movie or a show as one SQL command.</summary>
internal static class HeroCoreRead
{
    public static Task<HeroCore?> Read(
        MediaContext context,
        Viewer viewer,
        string kind,
        int id,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => Join(
                context,
                viewer,
                true,
                id,
                context.Tvs.Where(show => show.Id == id).AsCardRow(viewer.Language),
                HeroShapes.ShowScalars(context, viewer.UserId, id, viewer.Country),
                ct
            ),
            _ => Join(
                context,
                viewer,
                false,
                id,
                context.Movies.Where(movie => movie.Id == id).AsCardRow(viewer.Language),
                HeroShapes.MovieScalars(context, viewer.UserId, id, viewer.Country),
                ct
            ),
        };

    private static async Task<HeroCore?> Join<T>(
        MediaContext context,
        Viewer viewer,
        bool isShow,
        int id,
        IQueryable<TitleCardRow> cards,
        IQueryable<T> scalars,
        CancellationToken ct
    )
        where T : MovieScalar
    {
        Guid userId = viewer.UserId;
        // A show counts as watched once every episode with a file was finished.
        IQueryable<Episode> playable = context.Episodes.Where(episode =>
            episode.TvId == id && episode.VideoFiles.Any()
        );
        IQueryable<WatchHistory> history = context.WatchHistory.Where(play =>
            play.UserId == userId
        );

        HeroRow<T>? row = await cards
            .Join(
                scalars,
                card => card.Id,
                scalar => scalar.Id,
                (card, scalar) =>
                    new HeroRow<T>
                    {
                        Card = card,
                        Scalar = scalar,
                        OnWatchList = context.WatchListItems.Any(item =>
                            item.UserId == userId && (isShow ? item.TvId == id : item.MovieId == id)
                        ),
                        Watched = isShow
                            ? playable.Any()
                                && playable.All(episode =>
                                    history.Any(play => play.EpisodeId == episode.Id)
                                )
                            : history.Any(play => play.MovieId == id),
                    }
            )
            .AsNoTracking()
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);

        return row switch
        {
            null => null,
            _ => new(row.Card, row.Scalar.ToFacts(), row.OnWatchList, row.Watched),
        };
    }

    private sealed class HeroRow<T>
        where T : MovieScalar
    {
        public required TitleCardRow Card { get; init; }
        public required T Scalar { get; init; }
        public bool OnWatchList { get; init; }
        public bool Watched { get; init; }
    }
}
