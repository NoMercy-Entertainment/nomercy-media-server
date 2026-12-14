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

/// <summary>
/// The track lists and the card rows behind the music detail pages: one album, one artist, one
/// playlist, the liked tracks and the genres. Each list is flat rows, read in the order its page shows.
/// </summary>
public sealed partial class MusicDetailQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The playable tracks of an album: disc, then number.</summary>
    public Task<List<MusicTrackLine>> AlbumTracks(Guid userId, Guid id, CancellationToken ct) =>
        Lines(
            userId,
            context =>
                context
                    .AlbumTrack.Where(link => link.AlbumId == id)
                    .Where(link =>
                        link.Album.Library.LibraryUsers.Any(member => member.UserId == userId)
                    )
                    .Playable()
                    .Select(link => link.Track)
                    .InDiscOrder(),
            ct
        );

    /// <summary>The playable tracks of an artist: album, disc, number; one track per name, a liked one first.</summary>
    public async Task<List<MusicTrackLine>> ArtistTracks(Guid userId, Guid id, CancellationToken ct)
    {
        List<MusicTrackLine> lines = await Lines(
            userId,
            context =>
                context
                    .ArtistTrack.Where(link => link.ArtistId == id)
                    .Where(link =>
                        link.Artist.Library.LibraryUsers.Any(member => member.UserId == userId)
                    )
                    .Playable()
                    .Select(link => link.Track),
            ct
        );

        return InAlbumOrder(
            InAlbumOrder(lines.DistinctBy(line => line.Id))
                .GroupBy(line => UniqueNameKey(line.Name))
                .Select(group => group.FirstOrDefault(line => line.Favorite) ?? group.First())
        );
    }

    /// <summary>The playable tracks of one playlist of the user, by name.</summary>
    public Task<List<MusicTrackLine>> PlaylistTracks(Guid userId, Guid id, CancellationToken ct) =>
        Lines(
            userId,
            context =>
                context
                    .PlaylistTrack.Where(link => link.PlaylistId == id)
                    .Where(link => link.Playlist.UserId == userId)
                    .Playable()
                    .Select(link => link.Track)
                    .ByName(),
            ct
        );

    /// <summary>The playable tracks the user likes, by name.</summary>
    public Task<List<MusicTrackLine>> LikedTracks(Guid userId, CancellationToken ct) =>
        Lines(
            userId,
            context =>
                context
                    .TrackUser.Where(link => link.UserId == userId)
                    .Playable()
                    .Select(link => link.Track)
                    .ByName(),
            ct
        );

    /// <summary>The playable tracks of a genre the user sees: disc, then number.</summary>
    public Task<List<MusicTrackLine>> GenreTracks(Guid userId, Guid id, CancellationToken ct) =>
        Lines(
            userId,
            context =>
                context
                    .MusicGenres.Where(genre => genre.Id == id)
                    .Where(VisibleGenre(userId))
                    .SelectMany(genre => genre.MusicGenreTracks)
                    .Playable()
                    .Select(link => link.Track)
                    .InDiscOrder(),
            ct
        );

    private static List<MusicTrackLine> InAlbumOrder(IEnumerable<MusicTrackLine> lines) =>
        [
            .. lines
                .OrderBy(line => line.Album?.Name ?? string.Empty)
                .ThenBy(line => line.Disc)
                .ThenBy(line => line.Number),
        ];

    // Letters and digits of any script, lowercased; a name with none keeps its trimmed text.
    internal static string UniqueNameKey(string name)
    {
        string key = new([.. name.Where(char.IsLetterOrDigit)]);

        return key.Length switch
        {
            0 => name.Trim().ToLowerInvariant(),
            _ => key.ToLowerInvariant(),
        };
    }

    private async Task<List<MusicTrackLine>> Lines(
        Guid userId,
        Func<MediaContext, IQueryable<Track>> tracks,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await MusicTrackLines.Load(context, userId, tracks(context), ct);
    }
}
