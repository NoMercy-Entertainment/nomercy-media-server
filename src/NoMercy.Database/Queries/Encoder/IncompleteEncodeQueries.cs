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
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Encoder;

/// <summary>
/// The dashboard's quarantine list for encodes that could not finish, and the
/// media-side lookups needed to re-dispatch one.
/// </summary>
public sealed class IncompleteEncodeQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<IncompleteEncode>> GetAllAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .IncompleteEncodes.AsNoTracking()
            .OrderByDescending(row => row.LastSeenAt)
            .ToListAsync();
    }

    public static Task<int> PreviousAttemptsAsync(
        MediaContext context,
        long mediaId,
        string folderId,
        CancellationToken ct
    ) =>
        ForMedia(context, mediaId, folderId)
            .AsNoTracking()
            .Select(encode => encode.AttemptsMade)
            .FirstOrDefaultAsync(ct);

    internal static IQueryable<IncompleteEncode> ForMedia(
        MediaContext context,
        long mediaId,
        string folderId
    ) =>
        context.IncompleteEncodes.Where(encode =>
            encode.MediaId == mediaId && encode.FolderId == folderId
        );

    public async Task<IncompleteEncode?> FindAsync(int id)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.IncompleteEncodes.FindAsync(id).AsTask();
    }

    /// <summary>The library that owns the folder a quarantined encode lives in.</summary>
    public async Task<FolderLibrary?> FindFolderLibraryAsync(Ulid folderId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .FolderLibrary.AsNoTracking()
            .FirstOrDefaultAsync(folderLibrary => folderLibrary.FolderId == folderId);
    }

    /// <summary>The best available video file for a quarantined movie or episode.</summary>
    public async Task<VideoFile?> FindVideoFileForMediaAsync(int mediaId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .VideoFiles.AsNoTracking()
            .FirstOrDefaultAsync(videoFile =>
                videoFile.MovieId == mediaId || videoFile.EpisodeId == mediaId
            );
    }
}
