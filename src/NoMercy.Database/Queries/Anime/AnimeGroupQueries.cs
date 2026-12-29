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
using NoMercy.Database.Viewers;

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
public sealed class AnimeGroupQueries(ViewerContexts contexts)
{
    /// <summary>Whether any movie or show the viewer sees carries an anime theme.</summary>
    public async Task<bool> AnyThemedTitles(CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await context.GroupsWithTitles(AnimeGroupKind.Theme).AnyAsync(ct);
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
        await using MediaContext context = await contexts.Open(ct);

        List<GroupHeadRow> heads = await context.HeadsOf(kind, language).ToListAsync(ct);
        if (heads.Count == 0)
            return [];

        GroupTitles titles = await Titles(context, kind, ct);
        List<GroupRankRow> ranked = await Ranked(context, userId, kind, heads, titles, ct);
        List<int> topIds = AnimeGroupRanking.TopIds(ranked, order, kind, today, take);
        if (topIds.Count == 0)
            return [];

        GroupTitles top = titles.Of([.. topIds]);
        GroupArt art = await Art(context, top, ct);
        Dictionary<int, GroupHeadRow> headsById = heads.ToDictionary(head => head.Id);

        return
        [
            .. topIds
                .Select(id => Row(kind, headsById[id], top, art))
                .Where(row => row.TvShowsWithVideo > 0 || row.MoviesWithVideo > 0),
        ];
    }

    /// <summary>Every group of <paramref name="kind"/> with a playable title: by name, seasons newest first.</summary>
    public async Task<List<AnimeGroupRow>> Listed(
        AnimeGroupKind kind,
        string language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        List<GroupHeadRow> heads = SortedHeads(
            kind,
            await context.HeadsOf(kind, language).ToListAsync(ct)
        );
        GroupTitles titles = await Titles(context, kind, ct);
        GroupArt art = await Art(context, titles, ct);

        return
        [
            .. heads
                .Select(head => Row(kind, head, titles, art))
                .Where(row => row.TvShowsWithVideo > 0 || row.MoviesWithVideo > 0),
        ];
    }

    /// <summary>The name part of one group, without its titles; null when the viewer sees no title of it.</summary>
    public async Task<AnimeGroupRow?> Named(
        int id,
        AnimeGroupKind kind,
        string language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        return (await context.HeadsOf(kind, language).ToListAsync(ct))
            .Where(head => head.Id == id)
            .Select(head => Row(kind, head, new([], []), GroupArt.None))
            .FirstOrDefault();
    }

    private static List<GroupHeadRow> SortedHeads(AnimeGroupKind kind, List<GroupHeadRow> heads) =>
        kind switch
        {
            AnimeGroupKind.Season =>
            [
                .. heads
                    .OrderByDescending(head => head.Year)
                    .ThenBy(head => QuarterRank(head.Quarter))
                    .ThenBy(head => head.Id),
            ],
            _ =>
            [
                .. heads.OrderBy(head => head.Name, StringComparer.Ordinal).ThenBy(head => head.Id),
            ],
        };

    private static int QuarterRank(string quarter) =>
        quarter.ToUpperInvariant() switch
        {
            "WINTER" => 1,
            "SPRING" => 2,
            "SUMMER" => 3,
            "FALL" => 4,
            _ => 5,
        };

    /// <summary>The shows and movies of the groups, as the user sees them.</summary>
    private sealed record GroupTitles(List<GroupLink> Tv, List<MovieLinkRow> Movies)
    {
        public GroupTitles Of(HashSet<int> groups) =>
            new(
                [.. Tv.Where(link => groups.Contains(link.GroupId))],
                [.. Movies.Where(link => groups.Contains(link.GroupId))]
            );

        public IEnumerable<MovieLinkRow> PlayableMovies() => Movies.Where(link => link.Playable);
    }

    /// <summary>The playable titles per group and the posters picked for each group.</summary>
    private sealed record GroupArt(
        ILookup<int, GroupPosterRow> Tv,
        ILookup<int, GroupPosterRow> Movies,
        Dictionary<int, GroupPosterArt[]> Posters
    )
    {
        private static readonly ILookup<int, GroupPosterRow> Nothing = Array
            .Empty<GroupPosterRow>()
            .ToLookup(row => row.GroupId);

        public static GroupArt None => new(Nothing, Nothing, []);
    }

    private static async Task<GroupTitles> Titles(
        MediaContext context,
        AnimeGroupKind kind,
        CancellationToken ct
    ) =>
        new(
            await context.TvOf(kind).AsLinks().ToListAsync(ct),
            await context.MoviesOf(kind).AsLinks().ToListAsync(ct)
        );

    private static Task<List<GroupRankRow>> Ranked(
        MediaContext context,
        Guid userId,
        AnimeGroupKind kind,
        List<GroupHeadRow> heads,
        GroupTitles titles,
        CancellationToken ct
    ) =>
        AnimeGroupRankingQueries.RankRowsAsync(
            context,
            userId,
            [.. heads.Select(head => head.ForRanking(kind))],
            titles.Tv,
            [
                .. titles
                    .PlayableMovies()
                    .Select(link => new GroupMovieLink(link.GroupId, link.MovieId, link.AddedAt)),
            ],
            ct
        );

    private static async Task<GroupArt> Art(
        MediaContext context,
        GroupTitles top,
        CancellationToken ct
    )
    {
        List<GroupPosterRow> tvRows = await GroupItemPosters.PlayableTvRowsAsync(
            context,
            top.Tv,
            ct
        );
        List<GroupPosterRow> movieRows = [.. top.PlayableMovies().Select(PosterRow)];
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

        return new(
            tvRows.ToLookup(row => row.GroupId),
            movieRows.ToLookup(row => row.GroupId),
            posters
        );
    }

    private static GroupPosterRow PosterRow(MovieLinkRow link) =>
        new(link.GroupId, link.MovieId, link.AddedAt, link.TitleSort, null, link.Poster);

    private static AnimeGroupRow Row(
        AnimeGroupKind kind,
        GroupHeadRow head,
        GroupTitles top,
        GroupArt art
    ) =>
        new(
            kind,
            head.Id,
            head.TranslatedName ?? head.Name,
            head.Description,
            head.Year,
            head.Quarter,
            top.Movies.Count(link => link.GroupId == head.Id),
            top.Tv.Count(link => link.GroupId == head.Id),
            art.Movies[head.Id].Count(),
            art.Tv[head.Id].Count(),
            art.Posters.GetValueOrDefault(head.Id) ?? []
        );
}
