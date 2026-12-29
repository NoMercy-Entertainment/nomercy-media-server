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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Music;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Music;

/// <summary>What a play counts toward: the artist, album or playlist of the played track.</summary>
public sealed record PlayedCard
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public string? Cover { get; init; }
    public string? ColorPalette { get; init; }
}

/// <summary>The bricks the music rows are built from: who can play, and the card of each kind.</summary>
public static class MusicBricks
{
    /// <summary>The artists with a track that can play.</summary>
    public static IQueryable<Artist> Playable(this IQueryable<Artist> artists) =>
        artists.Where(artist =>
            artist.ArtistTrack.AsQueryable().Any(TrackAvailability.ArtistTrackIsPlayable)
        );

    /// <summary>The albums with a track that can play.</summary>
    public static IQueryable<Album> Playable(this IQueryable<Album> albums) =>
        albums.Where(album =>
            album.AlbumTrack.AsQueryable().Any(TrackAvailability.AlbumTrackIsPlayable)
        );

    /// <summary>The artists as cards: the note under the name is what tells two same names apart.</summary>
    public static IQueryable<MusicCardRow> AsCards(this IQueryable<Artist> artists) =>
        artists.Select(artist => new MusicCardRow(
            MusicKind.Artist,
            artist.Id.ToString(),
            artist.Name,
            artist.Cover,
            artist._colorPalette,
            artist.Disambiguation,
            artist.ArtistTrack.AsQueryable().Count(TrackAvailability.ArtistTrackIsPlayable)
        ));

    /// <summary>The albums as cards: the note under the name is the first artist by name.</summary>
    public static IQueryable<MusicCardRow> AsCards(this IQueryable<Album> albums) =>
        albums.Select(album => new MusicCardRow(
            MusicKind.Album,
            album.Id.ToString(),
            album.Name,
            album.Cover,
            album._colorPalette,
            album
                .AlbumArtist.OrderBy(link => link.Artist.Name)
                .Select(link => link.Artist.Name)
                .FirstOrDefault(),
            album.AlbumTrack.AsQueryable().Count(TrackAvailability.AlbumTrackIsPlayable)
        ));

    /// <summary>The playlists as cards: the note under the name is the description.</summary>
    public static IQueryable<MusicCardRow> AsCards(this IQueryable<Playlist> playlists) =>
        playlists.Select(playlist => new MusicCardRow(
            MusicKind.Playlist,
            playlist.Id.ToString(),
            playlist.Name,
            playlist.Cover,
            playlist._colorPalette,
            playlist.Description,
            playlist.Tracks.AsQueryable().Count(TrackAvailability.PlaylistTrackIsPlayable)
        ));

    /// <summary>The rows whose sort key starts with the letter; "#" and "_" are the rest, null is every row.</summary>
    public static IQueryable<T> InLetter<T>(
        this IQueryable<T> rows,
        Expression<Func<T, string>> key,
        string? letter
    )
    {
        if (letter is null)
            return rows;

        Expression lowered = Expression.Call(key.Body, nameof(string.ToLower), null);
        Expression test = letter switch
        {
            "#" or "_" => Expression.OrElse(
                Expression.LessThan(Compare(lowered, "a"), Expression.Constant(0)),
                Expression.GreaterThanOrEqual(Compare(lowered, "{"), Expression.Constant(0))
            ),
            _ => Expression.Call(
                lowered,
                nameof(string.StartsWith),
                null,
                Expression.Constant(letter.ToLowerInvariant())
            ),
        };

        return rows.Where(Expression.Lambda<Func<T, bool>>(test, key.Parameters));
    }

    /// <summary>The letters of the index ("#", "A" to "Z") that a sort key of the rows starts with, in index order.</summary>
    public static async Task<List<string>> LettersAsync<T>(
        this IQueryable<T> rows,
        Expression<Func<T, string>> key,
        CancellationToken ct
    ) =>
        AlphaBucket.Holding(
            await rows.Select(key).Select(name => name.Substring(0, 1)).Distinct().ToListAsync(ct)
        );

    private static MethodCallExpression Compare(Expression text, string bound) =>
        Expression.Call(
            typeof(string),
            nameof(string.Compare),
            null,
            text,
            Expression.Constant(bound)
        );

    /// <summary>One row per play by <paramref name="userId"/> of a track of a playable artist.</summary>
    public static IQueryable<PlayedCard> PlayedArtists(this MediaContext context, Guid userId) =>
        context
            .MusicPlays.Where(play => play.UserId == userId)
            .SelectMany(play => play.Track.ArtistTrack)
            .Select(link => link.Artist)
            .Playable()
            .Select(artist => new PlayedCard
            {
                Id = artist.Id,
                Name = artist.Name,
                Cover = artist.Cover,
                ColorPalette = artist._colorPalette,
            });

    /// <summary>One row per play by <paramref name="userId"/> of a track of a playable album.</summary>
    public static IQueryable<PlayedCard> PlayedAlbums(this MediaContext context, Guid userId) =>
        context
            .MusicPlays.Where(play => play.UserId == userId)
            .SelectMany(play => play.Track.AlbumTrack)
            .Select(link => link.Album)
            .Playable()
            .Select(album => new PlayedCard
            {
                Id = album.Id,
                Name = album.Name,
                Cover = album.Cover,
                ColorPalette = album._colorPalette,
            });

    /// <summary>One row per play, by anyone, of a track on a playlist of <paramref name="userId"/>.</summary>
    public static IQueryable<PlayedCard> PlayedPlaylists(this MediaContext context, Guid userId) =>
        context
            .MusicPlays.SelectMany(play => play.Track.PlaylistTrack)
            .Select(link => link.Playlist)
            .Where(playlist => playlist.UserId == userId)
            .Select(playlist => new PlayedCard
            {
                Id = playlist.Id,
                Name = playlist.Name,
                Cover = playlist.Cover,
                ColorPalette = playlist._colorPalette,
            });

    /// <summary>One card per played thing, the most played first; its track count is its play count.</summary>
    public static IQueryable<MusicCardRow> MostPlayed(
        this IQueryable<PlayedCard> plays,
        MusicKind kind
    ) =>
        plays
            .GroupBy(play => new
            {
                play.Id,
                play.Name,
                play.Cover,
                play.ColorPalette,
            })
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key.Id)
            .Select(group => new MusicCardRow(
                kind,
                group.Key.Id.ToString(),
                group.Key.Name,
                group.Key.Cover,
                group.Key.ColorPalette,
                null,
                group.Count()
            ));
}
