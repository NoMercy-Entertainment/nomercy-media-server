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
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.Dashboard;

/// <summary>One video file a person can pick to run an analysis on.</summary>
public sealed record VideoFileRow(
    Ulid Id,
    string Filename,
    string Quality,
    string? Duration,
    int? MovieId,
    int? EpisodeId
);

/// <summary>Video file lookups: the content analysis picker, and the file, its metadata and its access checks.</summary>
public sealed class VideoFileQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<VideoFile?> GetByIdAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .VideoFiles.AsNoTracking()
            .FirstOrDefaultAsync(file => file.Id == id, ct);
    }

    /// <summary>The file with its metadata when the user reaches it through its movie or episode; else null.</summary>
    public async Task<VideoFile?> GetForUserWithMetadataAsync(
        Ulid id,
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        VideoFile? file = await context
            .VideoFiles.AsNoTracking()
            .Include(vf => vf.Metadata)
            .FirstOrDefaultAsync(vf => vf.Id == id, ct);
        if (file is null)
            return null;

        if (
            file.MovieId is int movieId
            && await context.Movies.AnyAsync(
                m => m.Id == movieId && m.Library.LibraryUsers.Any(u => u.UserId == userId),
                ct
            )
        )
            return file;

        if (
            file.EpisodeId is int episodeId
            && await context.Episodes.AnyAsync(
                e => e.Id == episodeId && e.Tv.Library.LibraryUsers.Any(u => u.UserId == userId),
                ct
            )
        )
            return file;

        return null;
    }

    /// <summary>Whether <paramref name="folderId"/> is a library folder row.</summary>
    public async Task<bool> IsLibraryFolderAsync(Ulid folderId, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context.Folders.AsNoTracking().AnyAsync(f => f.Id == folderId, ct);
    }

    /// <summary>The probed chapters and tracks of a video file; null when it has none.</summary>
    public async Task<Metadata?> GetMetadataAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        VideoFile? file = await context
            .VideoFiles.AsNoTracking()
            .Include(videoFile => videoFile.Metadata)
            .FirstOrDefaultAsync(videoFile => videoFile.Id == id, ct);
        return file?.Metadata;
    }

    public async Task<bool> ExistsAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context.VideoFiles.AsNoTracking().AnyAsync(file => file.Id == id, ct);
    }

    /// <summary>Whether a video file is stored at this forward-slash host path.</summary>
    public async Task<bool> ExistsAtHostPathAsync(string hostPath, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .VideoFiles.AsNoTracking()
            .AnyAsync(file => file.HostFolder + "/" + file.Filename == hostPath, ct);
    }

    public async Task<List<Episode>> GetEncodedEpisodesForSeasonAsync(
        int seasonId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Episodes.AsNoTracking()
            .Include(episode => episode.VideoFiles)
            .Where(episode => episode.SeasonId == seasonId && episode.VideoFiles.Count > 0)
            .OrderBy(episode => episode.EpisodeNumber)
            .ThenBy(episode => episode.Id)
            .ToListAsync(ct);
    }

    /// <summary>Looks up the parent show id for a season, for response shaping.</summary>
    public async Task<int> GetShowIdForSeasonAsync(int seasonId, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Seasons.AsNoTracking()
            .Where(season => season.Id == seasonId)
            .Select(season => season.TvId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<VideoFileRow>> Files(string? search, int limit, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        string term = search?.Trim() ?? string.Empty;

        return await context
            .VideoFiles.AsNoTracking()
            .Where(file => term == string.Empty || file.Filename.Contains(term))
            .OrderBy(file => file.Filename)
            .Take(limit)
            .Select(file => new VideoFileRow(
                file.Id,
                file.Filename,
                file.Quality,
                file.Duration,
                file.MovieId,
                file.EpisodeId
            ))
            .ToListAsync(ct);
    }
}
