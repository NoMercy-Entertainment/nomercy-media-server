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
using NoMercy.Database.Queries.Imports;

namespace NoMercy.Database.Queries.Music;

public static class MusicScanEdits
{
    public static Task StoreGroupAsync(MediaContext context, ReleaseGroup insert) =>
        ImportRowUpserts.StoreOneAsync(
            context.ReleaseGroups,
            insert,
            row => new { row.Id },
            ImportRowUpserts.Copy<ReleaseGroup>(
                nameof(ReleaseGroup.Id),
                nameof(ReleaseGroup.Title),
                nameof(ReleaseGroup.Description),
                nameof(ReleaseGroup.Year),
                nameof(ReleaseGroup.LibraryId)
            )
        );

    public static Task StoreAlbumAsync(MediaContext context, Album insert) =>
        ImportRowUpserts.StoreOneAsync(
            context.Albums,
            insert,
            row => new { row.Id },
            ImportRowUpserts.Copy<Album>(
                nameof(Album.Id),
                nameof(Album.Name),
                nameof(Album.TitleSort),
                nameof(Album.Disambiguation),
                nameof(Album.Description),
                nameof(Album.Year),
                nameof(Album.Country),
                nameof(Album.Tracks),
                nameof(Album.LibraryId),
                nameof(Album.Folder),
                nameof(Album.FolderId),
                nameof(Album.HostFolder)
            )
        );

    public static Task StoreArtistAsync(MediaContext context, Artist insert) =>
        ImportRowUpserts.StoreOneAsync(
            context.Artists,
            insert,
            row => new { row.Id },
            ImportRowUpserts.Copy<Artist>(
                nameof(Artist.Id),
                nameof(Artist.Name),
                nameof(Artist.TitleSort),
                nameof(Artist.Disambiguation),
                nameof(Artist.Description),
                nameof(Artist.Folder),
                nameof(Artist.HostFolder),
                nameof(Artist.LibraryId),
                nameof(Artist.FolderId)
            )
        );

    public static Task StoreGenreAsync(MediaContext context, MusicGenre genreInsert) =>
        ImportRowUpserts.StoreOneAsync(
            context.MusicGenres,
            genreInsert,
            row => new { row.Id },
            ImportRowUpserts.Copy<MusicGenre>(nameof(MusicGenre.Id), nameof(MusicGenre.Name))
        );

    private static readonly string[] TrackMetadata =
    [
        nameof(Track.Id),
        nameof(Track.Name),
        nameof(Track.DiscNumber),
        nameof(Track.TrackNumber),
        nameof(Track.Date),
    ];

    public static Task StoreTrackAsync(MediaContext context, Track track, bool keepPlacement)
    {
        string[] fields = keepPlacement switch
        {
            true => TrackMetadata,
            false =>
            [
                .. TrackMetadata,
                nameof(Track.Folder),
                nameof(Track.FolderId),
                nameof(Track.HostFolder),
                nameof(Track.Duration),
                nameof(Track.Filename),
                nameof(Track.Quality),
            ],
        };
        return ImportRowUpserts.StoreOneAsync(
            context.Tracks,
            track,
            row => new { row.Id },
            ImportRowUpserts.Copy<Track>(fields)
        );
    }
}
