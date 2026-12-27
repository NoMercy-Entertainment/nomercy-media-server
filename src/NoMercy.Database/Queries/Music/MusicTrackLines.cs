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
using NoMercy.Database.Models.Music;

namespace NoMercy.Database.Queries.Music;

/// <summary>Reads the tracks of a query as flat lines: the track, then its artists and its album in two more queries.</summary>
internal static class MusicTrackLines
{
    public static IQueryable<Track> InDiscOrder(this IQueryable<Track> tracks) =>
        tracks
            .OrderBy(track => track.DiscNumber)
            .ThenBy(track => track.TrackNumber)
            .ThenBy(track => track.Id);

    public static IQueryable<Track> ByName(this IQueryable<Track> tracks) =>
        tracks.OrderBy(track => track.Name).ThenBy(track => track.Id);

    public static async Task<List<MusicTrackLine>> Load(
        MediaContext context,
        Guid userId,
        IQueryable<Track> tracks,
        CancellationToken ct
    )
    {
        List<TrackFlat> flat = await Flat(tracks, userId).ToListAsync(ct);
        List<Guid> ids = [.. flat.Select(row => row.Id).Distinct()];
        Dictionary<Guid, List<MusicRef>> artists = await ArtistsOf(context, ids, ct);
        Dictionary<Guid, AlbumOf> albums = await AlbumsOf(context, ids, ct);

        return [.. flat.Select(row => Line(row, artists, albums))];
    }

    private static IQueryable<TrackFlat> Flat(IQueryable<Track> tracks, Guid userId) =>
        tracks
            .Select(track => new TrackFlat(
                track.Id,
                track.Name,
                track.DiscNumber,
                track.TrackNumber,
                track.Duration,
                track.Cover,
                track.TrackUser.Any(link => link.UserId == userId),
                track.Date
            ))
            .AsNoTracking()
            .AsSingleQuery();

    private static async Task<Dictionary<Guid, List<MusicRef>>> ArtistsOf(
        MediaContext context,
        List<Guid> ids,
        CancellationToken ct
    )
    {
        var links = await context
            .ArtistTrack.Where(link => ids.Contains(link.TrackId))
            .Select(link => new
            {
                link.TrackId,
                link.ArtistId,
                link.Artist.Name,
            })
            .AsNoTracking()
            .ToListAsync(ct);

        return links
            .GroupBy(link => link.TrackId)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .DistinctBy(link => link.ArtistId)
                        .OrderBy(link => link.Name)
                        .ThenBy(link => link.ArtistId)
                        .Select(link => new MusicRef(link.ArtistId.ToString(), link.Name))
                        .ToList()
            );
    }

    private static async Task<Dictionary<Guid, AlbumOf>> AlbumsOf(
        MediaContext context,
        List<Guid> ids,
        CancellationToken ct
    )
    {
        List<AlbumOf> links = await context
            .AlbumTrack.Where(link => ids.Contains(link.TrackId))
            .Select(link => new AlbumOf(
                link.TrackId,
                link.AlbumId,
                link.Album.Name,
                link.Album.Cover,
                link.Album.Year
            ))
            .AsNoTracking()
            .ToListAsync(ct);

        return links
            .GroupBy(link => link.TrackId)
            .ToDictionary(
                group => group.Key,
                group =>
                    group.OrderBy(link => link.Name).ThenBy(link => link.AlbumId).First() with
                    {
                        Year = group.Min(link => link.Year),
                    }
            );
    }

    private static MusicTrackLine Line(
        TrackFlat row,
        Dictionary<Guid, List<MusicRef>> artists,
        Dictionary<Guid, AlbumOf> albums
    )
    {
        AlbumOf? album = albums.GetValueOrDefault(row.Id);

        return new(
            row.Id,
            row.Name,
            row.Disc,
            row.Number,
            row.Duration,
            album?.Cover ?? row.Cover,
            row.Favorite,
            artists.GetValueOrDefault(row.Id) ?? [],
            album switch
            {
                null => null,
                _ => new MusicRef(album.AlbumId.ToString(), album.Name),
            },
            row.Released
        )
        {
            // An album without a year stores 0.
            AlbumYear = album switch
            {
                { Year: > 0 and int year } => year,
                _ => null,
            },
        };
    }

    private sealed record TrackFlat(
        Guid Id,
        string Name,
        int Disc,
        int Number,
        string Duration,
        string? Cover,
        bool Favorite,
        DateTime? Released
    );

    private sealed record AlbumOf(Guid TrackId, Guid AlbumId, string Name, string? Cover, int Year);
}
