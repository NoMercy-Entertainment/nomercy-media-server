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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

/// <summary>Starts the file rescans of a library or a special; the old routes and the dashboard pages both call it.</summary>
public static class FileRescans
{
    /// <summary>One <see cref="FileRescanJob"/> per show and per movie the files belong to.</summary>
    public static async Task ForFilesAsync(
        IJobDispatcher jobDispatcher,
        MediaContext context,
        IReadOnlyCollection<int> episodeIds,
        IReadOnlyCollection<int> movieIds,
        CancellationToken ct
    )
    {
        foreach ((int id, Ulid libraryId) in await TitlesAsync(context, episodeIds, movieIds, ct))
            jobDispatcher.DispatchJob<FileRescanJob>(id, libraryId);
    }

    /// <summary>Rescans unchanged files whose stored facts were read wrong; never starts an encode.</summary>
    public static async Task ReReadFilesAsync(
        IJobDispatcher jobDispatcher,
        MediaContext context,
        IReadOnlyCollection<int> episodeIds,
        IReadOnlyCollection<int> movieIds,
        CancellationToken ct
    )
    {
        foreach ((int id, Ulid libraryId) in await TitlesAsync(context, episodeIds, movieIds, ct))
            jobDispatcher.DispatchJob(
                new FileRescanJob
                {
                    Id = id,
                    LibraryId = libraryId,
                    SkipScannedEvent = true,
                }
            );
    }

    private static async Task<List<(int Id, Ulid LibraryId)>> TitlesAsync(
        MediaContext context,
        IReadOnlyCollection<int> episodeIds,
        IReadOnlyCollection<int> movieIds,
        CancellationToken ct
    )
    {
        var shows = await context
            .Episodes.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(episode => episodeIds.Contains(episode.Id))
            .Select(episode => new { episode.TvId, episode.Tv.LibraryId })
            .Distinct()
            .ToListAsync(ct);
        var movies = await context
            .Movies.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(movie => movieIds.Contains(movie.Id))
            .Select(movie => new { movie.Id, movie.LibraryId })
            .ToListAsync(ct);

        return
        [
            .. shows.Select(show => (show.TvId, show.LibraryId)),
            .. movies.Select(movie => (movie.Id, movie.LibraryId)),
        ];
    }

    /// <summary>
    /// A music library has no movies or shows and its file matching runs over its own folders,
    /// so it dispatches one <see cref="LibraryScanJob"/>: the video path would delete its records.
    /// </summary>
    public static void ForLibrary(IJobDispatcher jobDispatcher, Library library)
    {
        if (library.Type == MediaTypes.MusicMediaType)
        {
            jobDispatcher.DispatchJob<LibraryScanJob>(library.Id);
            return;
        }

        foreach (LibraryMovie movie in library.LibraryMovies)
            jobDispatcher.DispatchJob<FileRescanJob>(movie.MovieId, movie.LibraryId);

        foreach (LibraryTv show in library.LibraryTvs)
            jobDispatcher.DispatchJob<FileRescanJob>(show.TvId, show.LibraryId);
    }

    /// <summary>
    /// One <see cref="FileRescanJob"/> per movie and per show of the special; a title seen before in
    /// <paramref name="alreadyDispatched"/> is skipped. Returns how many jobs it dispatched.
    /// </summary>
    public static int ForSpecial(
        IJobDispatcher jobDispatcher,
        Special special,
        HashSet<(int MediaId, Ulid LibraryId)> alreadyDispatched
    )
    {
        int count = 0;

        foreach ((int mediaId, Ulid libraryId) in SpecialTargets(special))
        {
            if (!alreadyDispatched.Add((mediaId, libraryId)))
                continue;

            jobDispatcher.DispatchJob<FileRescanJob>(mediaId, libraryId);
            count++;
        }

        return count;
    }

    private static IEnumerable<(int MediaId, Ulid LibraryId)> SpecialTargets(Special special) =>
        special
            .Items.Where(item => item.Movie is not null)
            .Select(item => (item.Movie!.Id, item.Movie.LibraryId))
            .Concat(
                special
                    .Items.Where(item => item.Episode is not null)
                    .Select(item => (item.Episode!.TvId, item.Episode.Tv.LibraryId))
            );
}
