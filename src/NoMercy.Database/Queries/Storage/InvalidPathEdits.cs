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

namespace NoMercy.Database.Queries.Storage;

public static class InvalidPathEdits
{
    public static Task<List<Track>> TracksAsync(
        MediaContext context,
        CancellationToken cancellationToken
    ) =>
        context
            .Tracks.Where(track =>
                track.Filename == null
                || track.Filename == ""
                || track.Filename == "/"
                || (track.Folder != null && track.Folder != "" && !track.Folder.StartsWith("/"))
            )
            .ToListAsync(cancellationToken);

    public static Task<List<VideoFile>> VideoFilesAsync(
        MediaContext context,
        CancellationToken cancellationToken
    ) =>
        context
            .VideoFiles.Where(videoFile =>
                videoFile.Filename == null
                || videoFile.Filename == ""
                || videoFile.Filename == "/"
                || (
                    videoFile.Folder != null
                    && videoFile.Folder != ""
                    && !videoFile.Folder.StartsWith("/")
                )
            )
            .ToListAsync(cancellationToken);

    public static void Remove(MediaContext context, List<Track> tracks, List<VideoFile> videoFiles)
    {
        context.Tracks.RemoveRange(tracks);
        context.VideoFiles.RemoveRange(videoFiles);
    }
}
