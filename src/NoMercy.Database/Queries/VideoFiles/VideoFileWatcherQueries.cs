// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.VideoFiles;

public static class VideoFileWatcherQueries
{
    public static Task<int> CountAsync(MediaContext context, CancellationToken ct) =>
        context.VideoFiles.CountAsync(ct);

    public static Task<List<int>> AffectedMoviesAsync(
        MediaContext context,
        List<string> hostFolders,
        string filename,
        CancellationToken ct
    ) =>
        AtPath(context, hostFolders, filename)
            .Where(file => file.MovieId != null)
            .Select(file => EF.Property<int>(file, nameof(VideoFile.MovieId)))
            .Distinct()
            .ToListAsync(ct);

    public static Task<List<int>> AffectedShowsAsync(
        MediaContext context,
        List<string> hostFolders,
        string filename,
        CancellationToken ct
    ) =>
        AtPath(context, hostFolders, filename)
            .Where(file => file.EpisodeId != null)
            .Join(
                context.Episodes,
                file => file.EpisodeId,
                episode => episode.Id,
                (file, episode) => episode.TvId
            )
            .Distinct()
            .ToListAsync(ct);

    public static Task<List<VideoFile>> ListForAutoEncodeAsync(
        MediaContext context,
        int mediaId,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.Where(file => file.MovieId == mediaId || file.EpisodeId == mediaId)
            .ToListAsync(ct);

    private static IQueryable<VideoFile> AtPath(
        MediaContext context,
        List<string> hostFolders,
        string filename
    ) =>
        context.VideoFiles.Where(file =>
            hostFolders.Contains(file.HostFolder) && file.Filename == filename
        );
}
