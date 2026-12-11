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
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Anime;

/// <summary>A group-to-show link, as the link table stores it.</summary>
public record GroupLink(int GroupId, int TvId);

/// <summary>
/// One title inside a group (an anime theme, demographic or season), as the
/// group card's poster mosaic needs it.
/// </summary>
public record GroupPosterRow(
    int GroupId,
    int ItemId,
    DateTime AddedAt,
    string TitleSort,
    string? TextlessPoster,
    string? Poster,
    int? TextlessImageId = null,
    bool IsMovie = false
)
{
    /// <summary>The poster the card shows for this title.</summary>
    public string? Path => TextlessPoster ?? Poster;
}

/// <summary>
/// A poster on a group card: its path, the one color the card draws with
/// (<see cref="CardColor.Pick"/>), and, for a poster that can be in front,
/// the palette its loading gradient needs. Raw paths only: the display edge builds the URLs.
/// </summary>
public record GroupPosterArt(
    string Src,
    PaletteColors? ColorPalette,
    string? Color = null,
    string? Backdrop = null
);

/// <summary>
/// Picks the posters a group card shows for a group that has no image of its
/// own: the posters of the titles inside it.
/// </summary>
public static class GroupItemPosters
{
    public const int Max = 9;

    // Only a poster that can be in front keeps its palette: it draws a gradient while it loads.
    public const int FrontPosters = 2;

    // The TV hero slides through the backdrops of this many titles per group.
    public const int HeroItems = 3;

    public const string PosterType = "poster";

    // One query over the distinct shows, joined to the links in memory: a playable test inside
    // the link query runs once per link row, and a show sits in many groups.
    public static async Task<List<GroupPosterRow>> PlayableTvRowsAsync(
        MediaContext context,
        List<GroupLink> links,
        CancellationToken ct
    )
    {
        List<int> tvIds = [.. links.Select(link => link.TvId).Distinct()];
        if (tvIds.Count == 0)
            return [];

        Dictionary<int, GroupPosterRow> playable = await context
            .Tvs.AsNoTracking()
            .Where(tv =>
                tvIds.Contains(tv.Id)
                && tv.Episodes.Any(episode =>
                    episode.SeasonNumber > 0 && episode.VideoFiles.Any(file => file.Folder != null)
                )
            )
            .Select(tv => new GroupPosterRow(0, tv.Id, tv.CreatedAt, tv.TitleSort, null, tv.Poster))
            .ToDictionaryAsync(row => row.ItemId, ct);

        return
        [
            .. links
                .Where(link => playable.ContainsKey(link.TvId))
                .Select(link => playable[link.TvId] with { GroupId = link.GroupId }),
        ];
    }

    // One image query per media kind over the distinct titles, then the paths by primary key:
    // a title sits in many groups, so there are far more link rows than titles.
    public static async Task<List<GroupPosterRow>> WithTextlessPostersAsync(
        MediaContext context,
        List<GroupPosterRow> tvRows,
        List<GroupPosterRow> movieRows,
        CancellationToken ct
    )
    {
        Dictionary<int, int?> tvImageIds = await context
            .TvTitles(IdsOf(tvRows))
            .TextlessPosterIds(ct);
        Dictionary<int, int?> movieImageIds = await context
            .MovieTitles(IdsOf(movieRows))
            .TextlessPosterIds(ct);

        List<int> imageIds =
        [
            .. tvImageIds.Values.Concat(movieImageIds.Values).OfType<int>().Distinct(),
        ];
        Dictionary<int, string> paths = await TitleArt.ReadFor(
            imageIds,
            () => context.ImagePaths(imageIds, ct)
        );

        return
        [
            .. tvRows.Select(row => WithTextlessPoster(row, tvImageIds, paths, false)),
            .. movieRows.Select(row => WithTextlessPoster(row, movieImageIds, paths, true)),
        ];
    }

    /// <summary>
    /// The posters of every group, each with its palette. The palettes are
    /// loaded after the pick, so only the posters a card shows are read.
    /// </summary>
    public static async Task<Dictionary<int, GroupPosterArt[]>> PickWithPalettesAsync(
        MediaContext context,
        List<GroupPosterRow> rows,
        CancellationToken ct
    )
    {
        Dictionary<int, GroupPosterRow[]> picked = Pick(rows);
        PaletteSet palettes = await Palettes(
            context,
            [.. picked.Values.SelectMany(group => group)],
            ct
        );
        BackdropSet backdrops = await Backdrops(
            context,
            [.. picked.Values.SelectMany(group => group.Take(HeroItems))],
            ct
        );

        return picked.ToDictionary(
            group => group.Key,
            group =>
                group.Value.Select((row, index) => Art(row, index, palettes, backdrops)).ToArray()
        );
    }

    /// <summary>
    /// Up to <see cref="Max"/> titles with a unique poster per group, first
    /// added title first. A new title only joins while the group has room, so
    /// once a group holds <see cref="Max"/> titles its posters stop changing.
    /// </summary>
    public static Dictionary<int, GroupPosterRow[]> Pick(IEnumerable<GroupPosterRow> rows) =>
        rows.GroupBy(row => row.GroupId)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .OrderBy(row => row.AddedAt)
                        .ThenBy(row => row.TitleSort, StringComparer.Ordinal)
                        .ThenBy(row => row.ItemId)
                        .Where(row => !string.IsNullOrEmpty(row.Path))
                        .DistinctBy(row => row.Path)
                        .Take(Max)
                        .ToArray()
            );

    // A textless poster has a palette of its own; a title's own poster uses the title's palette.
    private sealed record PaletteSet(
        Dictionary<int, PaletteColors?> Image,
        Dictionary<int, PaletteColors?> Tv,
        Dictionary<int, PaletteColors?> Movie
    )
    {
        public PaletteColors? Of(GroupPosterRow row) =>
            row switch
            {
                { TextlessImageId: { } imageId } => Image.GetValueOrDefault(imageId),
                { IsMovie: true } => Movie.GetValueOrDefault(row.ItemId),
                _ => Tv.GetValueOrDefault(row.ItemId),
            };
    }

    private sealed record BackdropSet(Dictionary<int, string?> Tv, Dictionary<int, string?> Movie)
    {
        public string? Of(GroupPosterRow row) =>
            row.IsMovie switch
            {
                true => Movie.GetValueOrDefault(row.ItemId),
                false => Tv.GetValueOrDefault(row.ItemId),
            };
    }

    private static List<int> IdsOf(IEnumerable<GroupPosterRow> rows) =>
        [.. rows.Select(row => row.ItemId).Distinct()];

    private static async Task<PaletteSet> Palettes(
        MediaContext context,
        List<GroupPosterRow> shown,
        CancellationToken ct
    )
    {
        List<int> imageIds = [.. shown.Select(row => row.TextlessImageId).OfType<int>().Distinct()];
        List<int> tvIds = IdsOf(shown.Where(row => row.TextlessImageId is null && !row.IsMovie));
        List<int> movieIds = IdsOf(shown.Where(row => row.TextlessImageId is null && row.IsMovie));

        return new(
            await TitleArt.ReadFor(imageIds, () => context.ImagePalettes(imageIds, ct)),
            await TitleArt.ReadFor(tvIds, () => context.TvTitles(tvIds).PosterPalettes(ct)),
            await TitleArt.ReadFor(movieIds, () => context.MovieTitles(movieIds).PosterPalettes(ct))
        );
    }

    // Backdrops only for the titles the hero slides through: one query per media kind.
    private static async Task<BackdropSet> Backdrops(
        MediaContext context,
        List<GroupPosterRow> hero,
        CancellationToken ct
    )
    {
        List<int> tvIds = IdsOf(hero.Where(row => !row.IsMovie));
        List<int> movieIds = IdsOf(hero.Where(row => row.IsMovie));

        return new(
            await TitleArt.ReadFor(tvIds, () => context.TvTitles(tvIds).Backdrops(ct)),
            await TitleArt.ReadFor(movieIds, () => context.MovieTitles(movieIds).Backdrops(ct))
        );
    }

    private static GroupPosterArt Art(
        GroupPosterRow row,
        int index,
        PaletteSet palettes,
        BackdropSet backdrops
    )
    {
        PaletteColors? palette = palettes.Of(row);
        PaletteColors? front = (index < FrontPosters) switch
        {
            true => palette,
            false => null,
        };
        string? backdrop = (index < HeroItems) switch
        {
            true => backdrops.Of(row),
            false => null,
        };

        return new(row.Path!, front, CardColor.Pick(palette), backdrop);
    }

    private static GroupPosterRow WithTextlessPoster(
        GroupPosterRow row,
        Dictionary<int, int?> imageIds,
        Dictionary<int, string> paths,
        bool isMovie
    )
    {
        int? imageId = imageIds.GetValueOrDefault(row.ItemId);
        string? textless = imageId switch
        {
            { } id => paths.GetValueOrDefault(id),
            null => null,
        };

        return row with
        {
            TextlessPoster = textless,
            TextlessImageId = imageId,
            IsMovie = row.IsMovie || isMovie,
        };
    }
}
