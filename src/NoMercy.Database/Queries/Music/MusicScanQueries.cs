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

namespace NoMercy.Database.Queries.Music;

public static class MusicScanQueries
{
    public static bool HasGroup(MediaContext context, Guid id) =>
        context.ReleaseGroups.AsNoTracking().Any(group => group.Id == id);

    public static bool HasCover(MediaContext context, Guid id) =>
        context.Albums.AsNoTracking().Any(album => album.Id == id && album.Cover != null);

    public static bool HasArtist(MediaContext context, Guid id) =>
        context.Artists.AsNoTracking().Any(artist => artist.Id == id);

    public static bool HasRecording(MediaContext context, Guid id) =>
        context
            .Tracks.AsNoTracking()
            .Any(track => track.Id == id && track.Filename != null && track.Duration != null);

    public static bool HasGenre(MediaContext context, Guid id) =>
        context.MusicGenres.AsNoTracking().Any(genre => genre.Id == id);

    public static bool HasTrack(MediaContext context, Guid id) =>
        context.Tracks.AsNoTracking().Any(track => track.Id == id);

    public static Task<Track?> TrackAsync(
        MediaContext context,
        Guid trackId,
        CancellationToken ct
    ) => context.Tracks.AsNoTracking().FirstOrDefaultAsync(row => row.Id == trackId, ct);

    public static async Task<TResult?> ReadTrackAsync<TResult>(
        IDbContextFactory<MediaContext> factory,
        Guid trackId,
        Func<Track, TResult?> project,
        CancellationToken ct
    )
        where TResult : class
    {
        await using MediaContext context = await factory.CreateDbContextAsync(ct);
        Track? track = await TrackAsync(context, trackId, ct);
        if (track is null)
            return null;

        return project(track);
    }

    public static Task<Track?> WithCreditsAsync(
        MediaContext context,
        Guid trackId,
        CancellationToken ct
    ) =>
        context
            .Tracks.AsNoTracking()
            .Include(track => track.ArtistTrack)
                .ThenInclude(link => link.Artist)
            .Include(track => track.AlbumTrack)
                .ThenInclude(link => link.Album)
            .FirstOrDefaultAsync(track => track.Id == trackId, ct);

    public static Task<Album?> WithTracksAsync(MediaContext context, Guid releaseId) =>
        context
            .Albums.Include(album => album.AlbumTrack)
                .ThenInclude(link => link.Track)
            .FirstOrDefaultAsync(album => album.Id == releaseId);

    public static Task<Artist> RequireArtistAsync(MediaContext context, Guid artistId) =>
        context.Artists.FirstAsync(artist => artist.Id == artistId);
}
