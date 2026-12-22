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
using Microsoft.EntityFrameworkCore.Query;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Music;

/// <summary>The building blocks the music genre reads share.</summary>
internal static class MusicGenreQueryExtensions
{
    public static IQueryable<MusicGenre> InLibrariesOfUser(
        this IQueryable<MusicGenre> genres,
        Guid userId
    )
    {
        return genres.Where(genre =>
            genre.AlbumMusicGenres.Any(g =>
                g.Album.Library.LibraryUsers.Any(u => u.UserId == userId)
            )
            || genre.ArtistMusicGenres.Any(g =>
                g.Artist.Library.LibraryUsers.Any(u => u.UserId == userId)
            )
        );
    }

    public static IQueryable<MusicGenre> WithPlayableTracksOnly(this IQueryable<MusicGenre> genres)
    {
        return genres.Where(genre =>
            genre.MusicGenreTracks.AsQueryable().Any(TrackAvailability.GenreTrackIsPlayable)
        );
    }

    public static IQueryable<MusicGenre> StartingWithLetter(
        this IQueryable<MusicGenre> genres,
        string letter
    )
    {
        return genres.Where(genre =>
            (letter == "_" || letter == "#")
                ? NonAlphabeticStarts.Characters.Any(p => genre.Name.StartsWith(p.ToLower()))
                : genre.Name.StartsWith(letter.ToLower())
        );
    }

    public static IQueryable<MusicGenre> OrderedByName(this IQueryable<MusicGenre> genres)
    {
        return genres.OrderBy(genre => genre.Name).ThenBy(genre => genre.Id);
    }

    public static IQueryable<MusicGenre> Page(
        this IQueryable<MusicGenre> genres,
        int take,
        int page
    )
    {
        return genres.Skip(page * take).Take(take);
    }

    public static IQueryable<MusicGenreCardRow> SelectCardRows(this IQueryable<MusicGenre> genres)
    {
        return genres.Select(genre => new MusicGenreCardRow
        {
            Id = genre.Id,
            Name = genre.Name,
            TrackCount = genre
                .MusicGenreTracks.AsQueryable()
                .Count(TrackAvailability.GenreTrackIsPlayable),
        });
    }

    public static IIncludableQueryable<
        MusicGenre,
        IEnumerable<MusicGenreTrack>
    > IncludePlayableTracks(this IQueryable<MusicGenre> genres)
    {
        return genres.Include(genre =>
            genre.MusicGenreTracks.AsQueryable().Where(TrackAvailability.GenreTrackIsPlayable)
        );
    }

    public static IQueryable<MusicGenre> IncludeTrackUserData(
        this IQueryable<MusicGenre> genres,
        Guid userId
    )
    {
        return genres
            .IncludePlayableTracks()
                .ThenInclude(genreTrack => genreTrack.Track)
                    .ThenInclude(track =>
                        track.TrackUser.Where(trackUser => trackUser.UserId == userId)
                    );
    }

    public static IQueryable<MusicGenre> IncludeTrackArtistTranslations(
        this IQueryable<MusicGenre> genres
    )
    {
        return genres.IncludeTrackArtists().ThenInclude(artist => artist.Translations);
    }

    public static IQueryable<MusicGenre> IncludeTrackArtistImages(
        this IQueryable<MusicGenre> genres
    )
    {
        return genres.IncludeTrackArtists().ThenInclude(artist => artist.Images);
    }

    public static IQueryable<MusicGenre> IncludeTrackAlbumTranslations(
        this IQueryable<MusicGenre> genres
    )
    {
        return genres.IncludeTrackAlbums().ThenInclude(album => album.Translations);
    }

    public static IQueryable<MusicGenre> IncludeTrackAlbumArtistImages(
        this IQueryable<MusicGenre> genres
    )
    {
        return genres
            .IncludeTrackAlbums()
                .ThenInclude(album => album.AlbumArtist)
                    .ThenInclude(albumArtist => albumArtist.Artist)
                        .ThenInclude(artist => artist.Images);
    }

    private static IIncludableQueryable<MusicGenre, Artist> IncludeTrackArtists(
        this IQueryable<MusicGenre> genres
    )
    {
        return genres
            .IncludePlayableTracks()
                .ThenInclude(genreTrack => genreTrack.Track)
                    .ThenInclude(track => track.ArtistTrack)
                        .ThenInclude(artistTrack => artistTrack.Artist);
    }

    private static IIncludableQueryable<MusicGenre, Album> IncludeTrackAlbums(
        this IQueryable<MusicGenre> genres
    )
    {
        return genres
            .IncludePlayableTracks()
                .ThenInclude(genreTrack => genreTrack.Track)
                    .ThenInclude(track => track.AlbumTrack)
                        .ThenInclude(albumTrack => albumTrack.Album);
    }
}
