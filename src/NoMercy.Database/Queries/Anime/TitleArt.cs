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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Anime;

/// <summary>The art of one show or movie, as one shape for both.</summary>
internal sealed class TitleArtSource
{
    public int Id { get; init; }
    public IEnumerable<Image> Images { get; init; } = [];
    public string? Palette { get; init; }
    public string? Backdrop { get; init; }
}

/// <summary>
/// The art reads of a poster mosaic. A show and a movie keep their art in their own tables; these
/// bricks name the table once, and every read after that is the same for both.
/// </summary>
internal static class TitleArt
{
    public static IQueryable<TitleArtSource> TvTitles(this MediaContext context, List<int> ids) =>
        context
            .Tvs.AsNoTracking()
            .Where(tv => ids.Contains(tv.Id))
            .Select(tv => new TitleArtSource
            {
                Id = tv.Id,
                Images = tv.Images,
                Palette = tv._colorPalette,
                Backdrop = tv.Backdrop,
            });

    public static IQueryable<TitleArtSource> MovieTitles(
        this MediaContext context,
        List<int> ids
    ) =>
        context
            .Movies.AsNoTracking()
            .Where(movie => ids.Contains(movie.Id))
            .Select(movie => new TitleArtSource
            {
                Id = movie.Id,
                Images = movie.Images,
                Palette = movie._colorPalette,
                Backdrop = movie.Backdrop,
            });

    // Read from the title side and pick only the image id: SQLite then walks the (title, type)
    // index. From the image side it scans every textless poster of the library.
    public static Task<Dictionary<int, int?>> TextlessPosterIds(
        this IQueryable<TitleArtSource> titles,
        CancellationToken ct
    ) =>
        titles
            .Select(title => new
            {
                title.Id,
                ImageId = title
                    .Images.Where(image =>
                        image.Type == ArtRules.PosterType && image.Iso6391 == null
                    )
                    .OrderByDescending(image => image.VoteAverage)
                    .ThenBy(image => image.Id)
                    .Select(image => (int?)image.Id)
                    .FirstOrDefault(),
            })
            .ToDictionaryAsync(title => title.Id, title => title.ImageId, ct);

    public static async Task<Dictionary<int, PaletteColors?>> PosterPalettes(
        this IQueryable<TitleArtSource> titles,
        CancellationToken ct
    ) =>
        (
            await titles.Select(title => new { title.Id, title.Palette }).ToListAsync(ct)
        ).ToDictionary(
            title => title.Id,
            title => ColorPalette.FromJsonOrNull(title.Palette)?.Poster
        );

    public static Task<Dictionary<int, string?>> Backdrops(
        this IQueryable<TitleArtSource> titles,
        CancellationToken ct
    ) =>
        titles
            .Select(title => new { title.Id, title.Backdrop })
            .ToDictionaryAsync(title => title.Id, title => title.Backdrop, ct);

    public static Task<Dictionary<int, string>> ImagePaths(
        this MediaContext context,
        List<int> ids,
        CancellationToken ct
    ) =>
        context
            .Images.AsNoTracking()
            .Where(image => ids.Contains(image.Id))
            .Select(image => new { image.Id, image.FilePath })
            .ToDictionaryAsync(image => image.Id, image => image.FilePath, ct);

    public static async Task<Dictionary<int, PaletteColors?>> ImagePalettes(
        this MediaContext context,
        List<int> ids,
        CancellationToken ct
    ) =>
        (
            await context
                .Images.AsNoTracking()
                .Where(image => ids.Contains(image.Id))
                .Select(image => new { image.Id, image._colorPalette })
                .ToListAsync(ct)
        ).ToDictionary(
            image => image.Id,
            image => ColorPalette.FromJsonOrNull(image._colorPalette)?.Image
        );

    /// <summary>The read for <paramref name="ids"/>; an empty list reads nothing and sends no query.</summary>
    public static async Task<Dictionary<int, TValue>> ReadFor<TValue>(
        List<int> ids,
        Func<Task<Dictionary<int, TValue>>> read
    ) =>
        ids.Count switch
        {
            0 => new Dictionary<int, TValue>(),
            _ => await read(),
        };
}
