// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Libraries;

public static class LibraryExportQueries
{
    public static Task<List<TResult>> LibrariesAsync<TResult>(
        MediaContext context,
        Expression<Func<Library, TResult>> projection,
        CancellationToken ct
    ) => context.Libraries.AsNoTracking().Select(projection).ToListAsync(ct);

    public static Task<List<TResult>> PresetsAsync<TResult>(
        MediaContext context,
        List<Ulid> wanted,
        Expression<Func<EncodingPreset, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .EncodingPresets.AsNoTracking()
            .Where(preset => wanted.Contains(preset.Id))
            .Select(projection)
            .ToListAsync(ct);

    public static Task<List<(Ulid LibraryId, Ulid PresetId, bool IsDefault)>> PresetLinksAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .FolderLibrary.AsNoTracking()
            .Join(
                context.EncodingPresetFolders.AsNoTracking(),
                link => link.FolderId,
                preset => preset.FolderId,
                (link, preset) =>
                    new ValueTuple<Ulid, Ulid, bool>(
                        link.LibraryId,
                        preset.PresetId,
                        preset.IsDefault
                    )
            )
            .ToListAsync(ct);

    public static Task<List<TResult>> FoldersAsync<TResult>(
        MediaContext context,
        Expression<Func<FolderLibrary, TResult>> projection,
        CancellationToken ct
    ) => context.FolderLibrary.AsNoTracking().Select(projection).ToListAsync(ct);

    public static Task<List<TResult>> ShowsAsync<TResult>(
        MediaContext context,
        Ulid? library,
        Func<IQueryable<LibraryTv>, Expression<Func<Tv, TResult>>> projection,
        CancellationToken ct
    )
    {
        IQueryable<Tv> rows = context.Tvs.AsNoTracking();
        if (library is { } only)
            rows = rows.Where(row => row.LibraryId == only);
        return rows.Select(projection(context.LibraryTv)).ToListAsync(ct);
    }

    public static Task<List<TResult>> MoviesAsync<TResult>(
        MediaContext context,
        Ulid? library,
        Expression<Func<Movie, TResult>> projection,
        CancellationToken ct
    )
    {
        IQueryable<Movie> rows = context.Movies.AsNoTracking();
        if (library is { } only)
            rows = rows.Where(row => row.LibraryId == only);
        return rows.Select(projection).ToListAsync(ct);
    }

    public static Task<List<TResult>> EpisodesAsync<TResult>(
        MediaContext context,
        int showId,
        Expression<Func<Episode, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .Episodes.AsNoTracking()
            .Where(episode => episode.TvId == showId)
            .OrderBy(episode => episode.SeasonNumber)
            .ThenBy(episode => episode.EpisodeNumber)
            .Select(projection)
            .ToListAsync(ct);

    public static Task<List<TResult>> ShowFilesAsync<TResult>(
        MediaContext context,
        int showId,
        Expression<Func<VideoFile, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .Where(file => file.Episode != null && file.Episode.TvId == showId)
            .Select(projection)
            .ToListAsync(ct);

    public static Task<List<TResult>> MovieFilesAsync<TResult>(
        MediaContext context,
        int movieId,
        Expression<Func<VideoFile, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .Where(file => file.MovieId == movieId)
            .Select(projection)
            .ToListAsync(ct);
}
