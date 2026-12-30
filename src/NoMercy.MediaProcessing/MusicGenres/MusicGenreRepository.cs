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

using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;

namespace NoMercy.MediaProcessing.MusicGenres;

public class MusicGenreRepository(MediaContext context) : IMusicGenreRepository
{
    public Task Store(MusicGenre genre) => MusicCatalogImportEdits.StoreGenreAsync(context, genre);

    public Task LinkToReleaseGroup(MusicGenreReleaseGroup genreReleaseGroup) =>
        MusicCatalogImportEdits.StoreReleaseGroupGenreAsync(context, genreReleaseGroup);

    public Task LinkToArtist(IEnumerable<ArtistMusicGenre> genreArtists) =>
        MusicCatalogImportEdits.StoreArtistGenresAsync(context, genreArtists);

    public Task LinkToRelease(IEnumerable<AlbumMusicGenre> genreReleases) =>
        MusicCatalogImportEdits.StoreAlbumGenresAsync(context, genreReleases);

    public Task LinkToRecording(IEnumerable<MusicGenreTrack> genreRecordings) =>
        MusicCatalogImportEdits.StoreTrackGenresAsync(context, genreRecordings);
}
