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

public static class ScanFileQueries
{
    public static Task UpsertAsync(MediaContext context, VideoFile videoFile) =>
        context
            .VideoFiles.Upsert(videoFile)
            .On(file => new { file.Filename, file.HostFolder })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        EpisodeId = incoming.EpisodeId,
                        MovieId = incoming.MovieId,
                        Folder = incoming.Folder,
                        HostFolder = incoming.HostFolder,
                        Filename = incoming.Filename,
                        FolderId = incoming.FolderId,
                        Share = incoming.Share,
                        Duration = incoming.Duration,
                        Languages = incoming.Languages,
                        Quality = incoming.Quality,
                        Subtitles = incoming.Subtitles,
                    }
            )
            .RunAsync();

    public static Task<VideoFile> StoredAsync(MediaContext context, VideoFile videoFile) =>
        context
            .VideoFiles.AsNoTracking()
            .FirstAsync(file =>
                file.Filename == videoFile.Filename && file.HostFolder == videoFile.HostFolder
            );

    public static Task<Movie?> MovieAsync(MediaContext context, int id) =>
        context.Movies.Where(movie => movie.Id == id).FirstOrDefaultAsync();

    public static Task<Tv?> ShowAsync(MediaContext context, int id) =>
        context.Tvs.Where(show => show.Id == id).FirstOrDefaultAsync();
}
