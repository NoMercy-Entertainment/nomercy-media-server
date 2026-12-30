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

namespace NoMercy.MediaProcessing.Recordings;

public class RecordingRepository(MediaContext context) : IRecordingRepository
{
    public Task Store(Track recording, bool update = false) =>
        RecordingImportEdits.Store(context, recording, update);

    public Task<bool> FileOwnedByOtherTrack(
        Guid albumId,
        Guid trackId,
        string hostFolder,
        string filename
    ) =>
        RecordingImportEdits.FileOwnedByOtherTrack(context, albumId, trackId, hostFolder, filename);

    public Task<int> RepointTrackFile(
        string fromHostFolder,
        string fromFilename,
        TrackFilePlacement to
    ) =>
        RecordingImportEdits.RepointTrackFile(
            context,
            fromHostFolder,
            fromFilename,
            (to.FolderId, to.Folder, to.HostFolder, to.Filename)
        );

    public Task LinkToRelease(AlbumTrack trackRelease) =>
        RecordingImportEdits.LinkToRelease(context, trackRelease);

    public Task LinkToArtist(ArtistTrack insert) =>
        MusicCatalogImportEdits.StoreArtistTrackAsync(context, insert);

    public Task LinkToLibrary(LibraryTrack libraryTrack) =>
        RecordingImportEdits.LinkTrackToLibraryAsync(context, libraryTrack);

    public Task LinkToLibrary(ArtistLibrary artistLibrary) =>
        MusicCatalogImportEdits.StoreArtistLibraryAsync(
            context,
            new(artistLibrary.ArtistId, artistLibrary.LibraryId)
        );

    public async Task<int> UpdateTrackLyricsAsync(
        Track track,
        string serializeObject,
        string? source,
        string? timing
    ) =>
        await RecordingImportEdits.UpdateTrackLyricsAsync(
            context,
            track,
            serializeObject,
            source,
            timing
        );
}
