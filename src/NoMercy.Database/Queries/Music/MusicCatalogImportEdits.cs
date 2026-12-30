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
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Imports;

namespace NoMercy.Database.Queries.Music;

public static class MusicCatalogImportEdits
{
    public static Task StoreArtistAsync(MediaContext context, Artist artist)
    {
        return ImportRowUpserts.StoreOneAsync(
            context.Artists,
            artist,
            e => new { e.Id },
            (stored, incoming) =>
                new()
                {
                    Id = incoming.Id,
                    Name = incoming.Name,
                    Disambiguation = incoming.Disambiguation,
                    Description = incoming.Description,

                    Folder = incoming.Folder,
                    HostFolder = incoming.HostFolder,
                    LibraryId = incoming.LibraryId,
                    FolderId = incoming.FolderId,
                }
        );
    }

    public static Task StoreArtistLibraryAsync(MediaContext context, ArtistLibrary artistLibrary)
    {
        return context
            .ArtistLibrary.Upsert(artistLibrary)
            .On(e => new { e.ArtistId, e.LibraryId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { ArtistId = incoming.ArtistId, LibraryId = incoming.LibraryId }
            )
            .RunAsync();
    }

    public static Task StoreArtistReleaseGroupAsync(
        MediaContext context,
        ArtistReleaseGroup artistReleaseGroup
    )
    {
        return context
            .ArtistReleaseGroup.Upsert(artistReleaseGroup)
            .On(e => new { e.ArtistId, e.ReleaseGroupId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { ArtistId = incoming.ArtistId, ReleaseGroupId = incoming.ReleaseGroupId }
            )
            .RunAsync();
    }

    public static Task StoreAlbumArtistAsync(MediaContext context, AlbumArtist artistRelease)
    {
        return context
            .AlbumArtist.Upsert(artistRelease)
            .On(e => new { e.AlbumId, e.ArtistId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AlbumId = incoming.AlbumId, ArtistId = incoming.ArtistId }
            )
            .RunAsync();
    }

    public static Task StoreArtistTrackAsync(MediaContext context, ArtistTrack artistRecording)
    {
        return context
            .ArtistTrack.Upsert(artistRecording)
            .On(e => new { e.ArtistId, e.TrackId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { ArtistId = incoming.ArtistId, TrackId = incoming.TrackId }
            )
            .RunAsync();
    }

    public static Task StoreAlbumAsync(MediaContext context, Album release)
    {
        return ImportRowUpserts.StoreOneAsync(
            context.Albums,
            release,
            e => new { e.Id },
            (stored, incoming) =>
                new()
                {
                    Id = incoming.Id,
                    Name = incoming.Name,
                    TitleSort = incoming.TitleSort,
                    Disambiguation = incoming.Disambiguation,
                    Description = incoming.Description,
                    Year = incoming.Year,
                    Country = incoming.Country,
                    Tracks = incoming.Tracks,
                    _colorPalette = incoming._colorPalette,
                    LibraryId = incoming.LibraryId,
                    Folder = incoming.Folder,
                    FolderId = incoming.FolderId,
                    HostFolder = incoming.HostFolder,
                    Cover = incoming.Cover,
                }
        );
    }

    public static Task StoreAlbumReleaseGroupAsync(
        MediaContext context,
        AlbumReleaseGroup albumReleaseGroup
    )
    {
        return context
            .AlbumReleaseGroup.Upsert(albumReleaseGroup)
            .On(e => new { e.AlbumId, e.ReleaseGroupId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AlbumId = incoming.AlbumId, ReleaseGroupId = incoming.ReleaseGroupId }
            )
            .RunAsync();
    }

    public static Task StoreAlbumLibraryAsync(MediaContext context, AlbumLibrary albumLibrary)
    {
        return context
            .AlbumLibrary.Upsert(albumLibrary)
            .On(e => new { e.AlbumId, e.LibraryId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AlbumId = incoming.AlbumId, LibraryId = incoming.LibraryId }
            )
            .RunAsync();
    }

    public static Task StoreReleaseGroupAsync(MediaContext context, ReleaseGroup releaseGroup)
    {
        return ImportRowUpserts.StoreOneAsync(
            context.ReleaseGroups,
            releaseGroup,
            e => new { e.Id },
            (stored, incoming) =>
                new()
                {
                    Id = incoming.Id,
                    Title = incoming.Title,
                    Description = incoming.Description,
                    Year = incoming.Year,
                    LibraryId = incoming.LibraryId,
                    Cover = incoming.Cover,
                }
        );
    }

    public static Task StoreGenreAsync(MediaContext context, MusicGenre genre) =>
        context
            .MusicGenres.Upsert(genre)
            .On(row => new { row.Id })
            .WhenMatched(stored => new() { Id = stored.Id, Name = stored.Name })
            .RunAsync();

    public static Task StoreReleaseGroupGenreAsync(
        MediaContext context,
        MusicGenreReleaseGroup genreReleaseGroup
    )
    {
        return context
            .MusicGenreReleaseGroup.Upsert(genreReleaseGroup)
            .On(e => new { e.GenreId, e.ReleaseGroupId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { GenreId = incoming.GenreId, ReleaseGroupId = incoming.ReleaseGroupId }
            )
            .RunAsync();
    }

    public static Task StoreArtistGenresAsync(
        MediaContext context,
        IEnumerable<ArtistMusicGenre> genreArtists
    )
    {
        return context
            .ArtistMusicGenre.UpsertRange(genreArtists)
            .On(e => new { e.MusicGenreId, e.ArtistId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { MusicGenreId = incoming.MusicGenreId, ArtistId = incoming.ArtistId }
            )
            .RunAsync();
    }

    public static Task StoreAlbumGenresAsync(
        MediaContext context,
        IEnumerable<AlbumMusicGenre> genreReleases
    )
    {
        return context
            .AlbumMusicGenre.UpsertRange(genreReleases)
            .On(e => new { e.MusicGenreId, e.AlbumId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { MusicGenreId = incoming.MusicGenreId, AlbumId = incoming.AlbumId }
            )
            .RunAsync();
    }

    public static Task StoreTrackGenresAsync(
        MediaContext context,
        IEnumerable<MusicGenreTrack> genreRecordings
    )
    {
        return context
            .MusicGenreTrack.UpsertRange(genreRecordings)
            .On(e => new { e.GenreId, e.TrackId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { GenreId = incoming.GenreId, TrackId = incoming.TrackId }
            )
            .RunAsync();
    }
}
