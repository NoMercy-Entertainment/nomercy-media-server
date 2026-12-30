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
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Storage;
using Serilog.Events;

namespace NoMercy.MediaProcessing.Artists;

public class ArtistRepository(MediaContext context) : IArtistRepository
{
    public Task StoreAsync(Artist artist)
    {
        if (HostFolderPath.ContainsSecondRoot(artist.HostFolder))
        {
            Logger.App(
                $"Skipping artist {artist.Id}: host folder holds a second root: '{artist.HostFolder}'",
                LogEventLevel.Error
            );
            return Task.CompletedTask;
        }

        return MusicCatalogImportEdits.StoreArtistAsync(context, artist);
    }

    public Task LinkToLibrary(ArtistLibrary artistLibrary) =>
        MusicCatalogImportEdits.StoreArtistLibraryAsync(context, artistLibrary);

    public Task LinkToReleaseGroup(ArtistReleaseGroup artistReleaseGroup) =>
        MusicCatalogImportEdits.StoreArtistReleaseGroupAsync(context, artistReleaseGroup);

    public Task LinkToRelease(AlbumArtist artistRelease) =>
        MusicCatalogImportEdits.StoreAlbumArtistAsync(context, artistRelease);

    public Task LinkToRecording(ArtistTrack artistRecording) =>
        MusicCatalogImportEdits.StoreArtistTrackAsync(context, artistRecording);
}
