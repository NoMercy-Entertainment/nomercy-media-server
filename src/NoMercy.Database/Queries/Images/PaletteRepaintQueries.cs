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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.Images;

/// <summary>
/// The rows of the library itself, a page at a time, whatever colors they have now. Titles that
/// are only suggested and people are left out: that is over a million pictures to download.
/// </summary>
public static class PaletteRepaintQueries
{
    private const string IdProperty = nameof(Image.Id);

    /// <summary>What a user sees first comes first.</summary>
    public static IReadOnlyList<string> Types { get; } =
    [
        "movie",
        "tv",
        "collection",
        "season",
        "image",
        "album",
        "artist",
        "playlist",
        "releasegroup",
        "episode",
        "track",
    ];

    public static Task<List<string>> PageAsync(
        MediaContext context,
        string entityType,
        long offset,
        int batchSize,
        CancellationToken ct = default
    ) =>
        entityType switch
        {
            "movie" => IdsAsync<Movie, int>(context.Movies, offset, batchSize, ct),
            "tv" => IdsAsync<Tv, int>(context.Tvs, offset, batchSize, ct),
            "collection" => IdsAsync<Collection, int>(context.Collections, offset, batchSize, ct),
            "season" => IdsAsync<Season, int>(context.Seasons, offset, batchSize, ct),
            "episode" => IdsAsync<Episode, int>(context.Episodes, offset, batchSize, ct),
            "image" => IdsAsync<Image, int>(ScreensaverPictures(context), offset, batchSize, ct),
            "album" => IdsAsync<Album, Guid>(context.Albums, offset, batchSize, ct),
            "artist" => IdsAsync<Artist, Guid>(context.Artists, offset, batchSize, ct),
            "playlist" => IdsAsync<Playlist, Guid>(context.Playlists, offset, batchSize, ct),
            "releasegroup" => IdsAsync<ReleaseGroup, Guid>(
                context.ReleaseGroups,
                offset,
                batchSize,
                ct
            ),
            "track" => IdsAsync<Track, Guid>(context.Tracks, offset, batchSize, ct),
            _ => Task.FromResult(new List<string>()),
        };

    // The backdrops and title logos that HomeRepository.GetScreensaverImagesAsync shows.
    private static IQueryable<Image> ScreensaverPictures(MediaContext context) =>
        context.Images.Where(image =>
            (image.MovieId != null || image.TvId != null)
            && (
                (
                    image.Type == "backdrop"
                    && (image.Iso6391 == null || image.Iso6391 == "")
                    && image.Height >= 1080
                ) || (image.Type == "logo" && image.Iso6391 == "en")
            )
        );

    private static async Task<List<string>> IdsAsync<TEntity, TId>(
        IQueryable<TEntity> rows,
        long offset,
        int batchSize,
        CancellationToken ct
    )
        where TEntity : ColorPaletteTimeStamps
        where TId : struct
    {
        List<TId> ids = await rows.AsNoTracking()
            .OrderBy(row => EF.Property<TId>(row, IdProperty))
            .Skip((int)offset)
            .Take(batchSize)
            .Select(row => EF.Property<TId>(row, IdProperty))
            .ToListAsync(ct);
        return [.. ids.Select(id => id.ToString() ?? string.Empty)];
    }
}
