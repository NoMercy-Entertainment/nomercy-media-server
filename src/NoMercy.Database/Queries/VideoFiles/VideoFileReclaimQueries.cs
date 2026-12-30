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

public static class VideoFileReclaimQueries
{
    public static Task<List<VideoFileScanRow>> ListFolderFilesAsync(
        MediaContext context,
        string hostFolder,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .Where(file => file.HostFolder == hostFolder)
            .Select(file => new VideoFileScanRow(
                file.HostFolder,
                file.Filename,
                file.Share,
                file.MovieId,
                file.EpisodeId,
                null,
                null,
                null,
                null,
                null
            ))
            .ToListAsync(ct);

    public static Task<List<VideoFileScanRow>> ListFilesWithTitlesAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .Select(file => new VideoFileScanRow(
                file.HostFolder,
                file.Filename,
                file.Share,
                file.MovieId,
                file.EpisodeId,
                EF.Property<Movie>(file, nameof(VideoFile.Movie)).Title,
                EF.Property<Episode>(file, nameof(VideoFile.Episode)).Tv.Title,
                EF.Property<Episode>(file, nameof(VideoFile.Episode)).Tv.MediaType,
                (int?)EF.Property<Episode>(file, nameof(VideoFile.Episode)).SeasonNumber,
                (int?)EF.Property<Episode>(file, nameof(VideoFile.Episode)).EpisodeNumber
            ))
            .ToListAsync(ct);
}
