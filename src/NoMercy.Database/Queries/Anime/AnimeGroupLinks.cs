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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.Anime;

/// <summary>A show in an anime group of any kind.</summary>
internal sealed class TvOfGroup
{
    public int GroupId { get; init; }
    public Tv Tv { get; init; } = null!;
}

/// <summary>A movie in an anime group of any kind.</summary>
internal sealed class MovieOfGroup
{
    public int GroupId { get; init; }
    public Movie Movie { get; init; } = null!;
}

/// <summary>A movie link the user sees. All count in the total; the playable ones rank and show.</summary>
internal sealed record MovieLinkRow(
    int GroupId,
    int MovieId,
    DateTime AddedAt,
    string TitleSort,
    string? Poster,
    bool Playable
);

/// <summary>
/// The titles of the anime themes, demographics and seasons as one shape. Each kind has its own
/// link table; these bricks name the table once, and every read after that is the same for all kinds.
/// </summary>
internal static class AnimeGroupLinks
{
    public static IQueryable<TvOfGroup> TvOf(this MediaContext context, AnimeGroupKind kind) =>
        kind switch
        {
            AnimeGroupKind.Theme => context
                .AnimeThemeTv.AsNoTracking()
                .Select(link => new TvOfGroup { GroupId = link.AnimeThemeId, Tv = link.Tv }),
            AnimeGroupKind.Demographic => context
                .AnimeDemographicTv.AsNoTracking()
                .Select(link => new TvOfGroup { GroupId = link.AnimeDemographicId, Tv = link.Tv }),
            AnimeGroupKind.Season => context
                .AnimeSeasonTv.AsNoTracking()
                .Select(link => new TvOfGroup { GroupId = link.AnimeSeasonId, Tv = link.Tv }),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    public static IQueryable<MovieOfGroup> MoviesOf(
        this MediaContext context,
        AnimeGroupKind kind
    ) =>
        kind switch
        {
            AnimeGroupKind.Theme => context
                .AnimeThemeMovie.AsNoTracking()
                .Select(link => new MovieOfGroup
                {
                    GroupId = link.AnimeThemeId,
                    Movie = link.Movie,
                }),
            AnimeGroupKind.Demographic => context
                .AnimeDemographicMovie.AsNoTracking()
                .Select(link => new MovieOfGroup
                {
                    GroupId = link.AnimeDemographicId,
                    Movie = link.Movie,
                }),
            AnimeGroupKind.Season => context
                .AnimeSeasonMovie.AsNoTracking()
                .Select(link => new MovieOfGroup
                {
                    GroupId = link.AnimeSeasonId,
                    Movie = link.Movie,
                }),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    public static IQueryable<TvOfGroup> SeenBy(this IQueryable<TvOfGroup> links, Guid userId) =>
        links.Where(link => link.Tv.Library.LibraryUsers.Any(access => access.UserId == userId));

    public static IQueryable<MovieOfGroup> SeenBy(
        this IQueryable<MovieOfGroup> links,
        Guid userId
    ) =>
        links.Where(link => link.Movie.Library.LibraryUsers.Any(access => access.UserId == userId));

    /// <summary>The ids of the groups that hold a title the user sees.</summary>
    public static IQueryable<int> GroupsSeenBy(
        this MediaContext context,
        AnimeGroupKind kind,
        Guid userId
    ) =>
        context
            .TvOf(kind)
            .SeenBy(userId)
            .Select(link => link.GroupId)
            .Concat(context.MoviesOf(kind).SeenBy(userId).Select(link => link.GroupId));

    public static IQueryable<GroupLink> AsLinks(this IQueryable<TvOfGroup> links) =>
        links.Select(link => new GroupLink(link.GroupId, link.Tv.Id));

    public static IQueryable<MovieLinkRow> AsLinks(this IQueryable<MovieOfGroup> links) =>
        links.Select(link => new MovieLinkRow(
            link.GroupId,
            link.Movie.Id,
            link.Movie.CreatedAt,
            link.Movie.TitleSort,
            link.Movie.Poster,
            link.Movie.VideoFiles.Any(file => file.Folder != null)
        ));
}
