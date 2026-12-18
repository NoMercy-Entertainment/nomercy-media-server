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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.Jobs;

/// <summary>
/// Media-side lookups behind the dashboard's encoder-queue cards — the movie,
/// episode, track and folder details a queued job's payload only carries an
/// id for.
/// </summary>
public sealed class QueueCardMediaQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>Folders with their linked encoding presets, for the "Profile" field.</summary>
    public async Task<List<Folder>> GetFoldersWithPresetsAsync(List<Ulid> folderIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .Folders.AsNoTracking()
            .Where(folder => folderIds.Contains(folder.Id))
            .Include(folder => folder.EncodingPresetFolders)
                .ThenInclude(link => link.Preset)
            .ToListAsync();
    }

    public async Task<List<Movie>> GetMoviesAsync(List<int> movieIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .Movies.AsNoTracking()
            .Where(movie => movieIds.Contains(movie.Id))
            .ToListAsync();
    }

    /// <summary>Episodes with their show, needed to build the episode's display title.</summary>
    public async Task<List<Episode>> GetEpisodesWithShowAsync(List<int> episodeIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .Episodes.AsNoTracking()
            .Where(episode => episodeIds.Contains(episode.Id))
            .Include(episode => episode.Tv)
            .ToListAsync();
    }

    /// <summary>Seasons with their show, for the intro/credits analysis cards.</summary>
    public async Task<List<Season>> GetSeasonsWithShowAsync(List<int> seasonIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .Seasons.AsNoTracking()
            .Where(season => seasonIds.Contains(season.Id))
            .Include(season => season.Tv)
            .ToListAsync();
    }

    /// <summary>Tracks with their album link, needed to build the track's display name.</summary>
    public async Task<List<Track>> GetTracksWithAlbumAsync(List<Guid> trackIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .Tracks.AsNoTracking()
            .Playable()
            .Where(track => trackIds.Contains(track.Id))
            .Include(track => track.AlbumTrack)
                .ThenInclude(albumTrack => albumTrack.Album)
            .ToListAsync();
    }

    /// <summary>Video files for a set of host folders, with their episode/movie for maintenance cards.</summary>
    public async Task<List<VideoFile>> GetVideoFilesByHostFoldersAsync(List<string> hostFolders)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .VideoFiles.AsNoTracking()
            .Where(file => hostFolders.Contains(file.HostFolder))
            .Include(file => file.Episode)
                .ThenInclude(episode => episode!.Tv)
            .Include(file => file.Movie)
            .ToListAsync();
    }

    /// <summary>Source runtimes keyed by the full input path in queued video jobs.</summary>
    public async Task<Dictionary<string, double>> GetVideoDurationsByInputPathsAsync(
        List<string> inputPaths
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        List<string> filenames =
        [
            .. inputPaths.Select(path => Path.GetFileName(path)).OfType<string>().Distinct(),
        ];
        List<VideoFile> files = await context
            .VideoFiles.AsNoTracking()
            .Where(file => filenames.Contains(file.Filename))
            .ToListAsync();

        HashSet<string> requestedPaths = [.. inputPaths.Select(path => path.Replace('\\', '/'))];
        Dictionary<string, double> durations = [];
        foreach (VideoFile file in files)
        {
            string path = file.HostFolder.TrimEnd('/') + "/" + file.Filename.TrimStart('/');
            if (
                requestedPaths.Contains(path)
                && TimeSpan.TryParse(file.Duration, out TimeSpan duration)
                && duration > TimeSpan.Zero
            )
                durations[path] = duration.TotalSeconds;
        }

        return durations;
    }

    /// <summary>
    /// Tracks already encoded per release — the real numerator for an album
    /// card's progress, since the metadata-declared total never moves once set.
    /// </summary>
    public async Task<Dictionary<Guid, int>> GetEncodedTrackCountsByReleaseAsync(
        List<Guid> releaseIds
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .AlbumTrack.AsNoTracking()
            .Playable()
            .Where(link => releaseIds.Contains(link.AlbumId))
            .GroupBy(link => link.AlbumId)
            .ToDictionaryAsync(group => group.Key, group => group.Count());
    }

    public async Task<Dictionary<Guid, string?>> GetAlbumCoversAsync(List<Guid> releaseIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .Albums.AsNoTracking()
            .Where(album => releaseIds.Contains(album.Id))
            .ToDictionaryAsync(album => album.Id, album => album.Cover);
    }

    /// <summary>
    /// The same release's cover read off its tracks, for a release whose own
    /// row has not been filled in yet by the cover-art job.
    /// </summary>
    public async Task<Dictionary<Guid, string?>> GetFallbackTrackCoversAsync(List<Guid> releaseIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        List<AlbumCoverRow> trackCovers = await context
            .AlbumTrack.AsNoTracking()
            .Playable()
            .Where(link => releaseIds.Contains(link.AlbumId) && link.Track.Cover != null)
            .Select(link => new AlbumCoverRow(link.AlbumId, link.Track.Cover))
            .ToListAsync();

        Dictionary<Guid, string?> covers = [];
        foreach (IGrouping<Guid, AlbumCoverRow> group in trackCovers.GroupBy(row => row.ReleaseId))
            covers[group.Key] = group.First().Cover;

        return covers;
    }

    private sealed record AlbumCoverRow(Guid ReleaseId, string? Cover);
}
