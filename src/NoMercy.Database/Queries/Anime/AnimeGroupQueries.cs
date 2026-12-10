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

namespace NoMercy.Database.Queries.Anime;

/// <summary>
/// One anime theme, demographic or season of a carousel row, raw. <see cref="Name"/> is the
/// translated name when there is one; a season has no name and is read by year and quarter.
/// </summary>
public sealed record AnimeGroupRow(
    AnimeGroupKind Kind,
    int Id,
    string Name,
    string? Description,
    int Year,
    string Quarter,
    int TotalMovies,
    int TotalTvShows,
    int MoviesWithVideo,
    int TvShowsWithVideo,
    GroupPosterArt[] Posters
);

/// <summary>The anime theme, demographic and season rows of the library overview.</summary>
public sealed class AnimeGroupQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>Whether any movie or show on the server carries an anime theme.</summary>
    public async Task<bool> AnyThemedTitles(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .AnimeThemeTv.AsNoTracking()
            .Select(link => link.AnimeThemeId)
            .Concat(context.AnimeThemeMovie.AsNoTracking().Select(link => link.AnimeThemeId))
            .AnyAsync(ct);
    }

    /// <summary>
    /// The <paramref name="take"/> groups of <paramref name="kind"/> the user sees first, in
    /// <paramref name="order"/>. A group without a title the user can play is left out.
    /// </summary>
    public async Task<List<AnimeGroupRow>> Rows(
        Guid userId,
        AnimeGroupKind kind,
        AnimeCarouselOrder order,
        DateOnly today,
        int take,
        string language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<GroupHeadRow> heads = await Heads(context, kind, userId, language).ToListAsync(ct);
        if (heads.Count == 0)
            return [];

        List<GroupLink> tvLinks = await TvLinks(context, kind, userId).ToListAsync(ct);
        List<MovieLinkRow> movieLinks = await MovieLinks(context, kind, userId).ToListAsync(ct);

        List<GroupRankRow> rankRows = await AnimeGroupRankingQueries.RankRowsAsync(
            context,
            userId,
            [
                .. heads.Select(head => new GroupHead(
                    head.Id,
                    RankTitle(kind, head),
                    head.Year,
                    head.Quarter
                )),
            ],
            tvLinks,
            [
                .. movieLinks
                    .Where(link => link.Playable)
                    .Select(link => new GroupMovieLink(link.GroupId, link.MovieId, link.AddedAt)),
            ],
            ct
        );
        List<int> topIds = AnimeGroupRanking.TopIds(rankRows, order, kind, today, take);
        if (topIds.Count == 0)
            return [];

        HashSet<int> top = [.. topIds];
        List<GroupLink> topTvLinks = [.. tvLinks.Where(link => top.Contains(link.GroupId))];
        List<MovieLinkRow> topMovieLinks =
        [
            .. movieLinks.Where(link => top.Contains(link.GroupId)),
        ];

        List<GroupPosterRow> tvRows = await GroupItemPosters.PlayableTvRowsAsync(
            context,
            topTvLinks,
            ct
        );
        List<GroupPosterRow> movieRows =
        [
            .. topMovieLinks
                .Where(link => link.Playable)
                .Select(link => new GroupPosterRow(
                    link.GroupId,
                    link.MovieId,
                    link.AddedAt,
                    link.TitleSort,
                    null,
                    link.Poster
                )),
        ];

        List<GroupPosterRow> posterRows = await GroupItemPosters.WithTextlessPostersAsync(
            context,
            tvRows,
            movieRows,
            ct
        );
        Dictionary<int, GroupPosterArt[]> posters = await GroupItemPosters.PickWithPalettesAsync(
            context,
            posterRows,
            ct
        );

        Dictionary<int, GroupHeadRow> headsById = heads.ToDictionary(head => head.Id);
        ILookup<int, GroupLink> tvByGroup = topTvLinks.ToLookup(link => link.GroupId);
        ILookup<int, MovieLinkRow> moviesByGroup = topMovieLinks.ToLookup(link => link.GroupId);
        ILookup<int, GroupPosterRow> playableTvByGroup = tvRows.ToLookup(row => row.GroupId);
        ILookup<int, GroupPosterRow> playableMoviesByGroup = movieRows.ToLookup(row => row.GroupId);

        return
        [
            .. topIds
                .Select(id => new AnimeGroupRow(
                    kind,
                    id,
                    headsById[id].TranslatedName ?? headsById[id].Name,
                    headsById[id].Description,
                    headsById[id].Year,
                    headsById[id].Quarter,
                    moviesByGroup[id].Count(),
                    tvByGroup[id].Count(),
                    playableMoviesByGroup[id].Count(),
                    playableTvByGroup[id].Count(),
                    posters.GetValueOrDefault(id) ?? []
                ))
                .Where(row => row.TvShowsWithVideo > 0 || row.MoviesWithVideo > 0),
        ];
    }

    private sealed record GroupHeadRow(
        int Id,
        string Name,
        string? TranslatedName,
        string? Description,
        int Year,
        string Quarter
    );

    private sealed record MovieLinkRow(
        int GroupId,
        int MovieId,
        DateTime AddedAt,
        string TitleSort,
        string? Poster,
        bool Playable
    );

    // The ranking sorts themes and demographics by their own name, seasons by "year quarter".
    private static string RankTitle(AnimeGroupKind kind, GroupHeadRow head) =>
        kind switch
        {
            AnimeGroupKind.Season => $"{head.Year} {head.Quarter}",
            _ => head.Name,
        };

    private static IQueryable<GroupHeadRow> Heads(
        MediaContext context,
        AnimeGroupKind kind,
        Guid userId,
        string language
    ) =>
        kind switch
        {
            AnimeGroupKind.Theme => context
                .AnimeThemes.AsNoTracking()
                .Where(theme =>
                    theme.AnimeThemeMovies.Any(link =>
                        link.Movie.Library.LibraryUsers.Any(u => u.UserId == userId)
                    )
                    || theme.AnimeThemeTvShows.Any(link =>
                        link.Tv.Library.LibraryUsers.Any(u => u.UserId == userId)
                    )
                )
                .Select(theme => new GroupHeadRow(
                    theme.Id,
                    theme.Name,
                    theme
                        .Translations.Where(t => t.Iso6391 == language)
                        .Select(t => t.Name)
                        .FirstOrDefault(),
                    theme.Description,
                    0,
                    string.Empty
                )),
            AnimeGroupKind.Demographic => context
                .AnimeDemographics.AsNoTracking()
                .Where(demographic =>
                    demographic.AnimeDemographicMovies.Any(link =>
                        link.Movie.Library.LibraryUsers.Any(u => u.UserId == userId)
                    )
                    || demographic.AnimeDemographicTvShows.Any(link =>
                        link.Tv.Library.LibraryUsers.Any(u => u.UserId == userId)
                    )
                )
                .Select(demographic => new GroupHeadRow(
                    demographic.Id,
                    demographic.Name,
                    demographic
                        .Translations.Where(t => t.Iso6391 == language)
                        .Select(t => t.Name)
                        .FirstOrDefault(),
                    null,
                    0,
                    string.Empty
                )),
            AnimeGroupKind.Season => context
                .AnimeSeasons.AsNoTracking()
                .Where(season =>
                    season.AnimeSeasonMovies.Any(link =>
                        link.Movie.Library.LibraryUsers.Any(u => u.UserId == userId)
                    )
                    || season.AnimeSeasonTvShows.Any(link =>
                        link.Tv.Library.LibraryUsers.Any(u => u.UserId == userId)
                    )
                )
                .Select(season => new GroupHeadRow(
                    season.Id,
                    string.Empty,
                    null,
                    null,
                    season.Year,
                    season.Quarter
                )),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    private static IQueryable<GroupLink> TvLinks(
        MediaContext context,
        AnimeGroupKind kind,
        Guid userId
    ) =>
        kind switch
        {
            AnimeGroupKind.Theme => context
                .AnimeThemeTv.AsNoTracking()
                .Where(link => link.Tv.Library.LibraryUsers.Any(u => u.UserId == userId))
                .Select(link => new GroupLink(link.AnimeThemeId, link.TvId)),
            AnimeGroupKind.Demographic => context
                .AnimeDemographicTv.AsNoTracking()
                .Where(link => link.Tv.Library.LibraryUsers.Any(u => u.UserId == userId))
                .Select(link => new GroupLink(link.AnimeDemographicId, link.TvId)),
            AnimeGroupKind.Season => context
                .AnimeSeasonTv.AsNoTracking()
                .Where(link => link.Tv.Library.LibraryUsers.Any(u => u.UserId == userId))
                .Select(link => new GroupLink(link.AnimeSeasonId, link.TvId)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    // Every movie link the user sees: all of them count in the total, the playable ones rank and show.
    private static IQueryable<MovieLinkRow> MovieLinks(
        MediaContext context,
        AnimeGroupKind kind,
        Guid userId
    ) =>
        kind switch
        {
            AnimeGroupKind.Theme => context
                .AnimeThemeMovie.AsNoTracking()
                .Where(link => link.Movie.Library.LibraryUsers.Any(u => u.UserId == userId))
                .Select(link => new MovieLinkRow(
                    link.AnimeThemeId,
                    link.MovieId,
                    link.Movie.CreatedAt,
                    link.Movie.TitleSort,
                    link.Movie.Poster,
                    link.Movie.VideoFiles.Any(v => v.Folder != null)
                )),
            AnimeGroupKind.Demographic => context
                .AnimeDemographicMovie.AsNoTracking()
                .Where(link => link.Movie.Library.LibraryUsers.Any(u => u.UserId == userId))
                .Select(link => new MovieLinkRow(
                    link.AnimeDemographicId,
                    link.MovieId,
                    link.Movie.CreatedAt,
                    link.Movie.TitleSort,
                    link.Movie.Poster,
                    link.Movie.VideoFiles.Any(v => v.Folder != null)
                )),
            AnimeGroupKind.Season => context
                .AnimeSeasonMovie.AsNoTracking()
                .Where(link => link.Movie.Library.LibraryUsers.Any(u => u.UserId == userId))
                .Select(link => new MovieLinkRow(
                    link.AnimeSeasonId,
                    link.MovieId,
                    link.Movie.CreatedAt,
                    link.Movie.TitleSort,
                    link.Movie.Poster,
                    link.Movie.VideoFiles.Any(v => v.Folder != null)
                )),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
}
