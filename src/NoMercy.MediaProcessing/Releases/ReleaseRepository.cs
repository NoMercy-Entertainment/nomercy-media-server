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
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Storage;
using Serilog.Events;

namespace NoMercy.MediaProcessing.Releases;

public class ReleaseRepository(MediaContext context) : IReleaseRepository
{
    public Task Store(Album release)
    {
        if (HostFolderPath.ContainsSecondRoot(release.HostFolder))
        {
            Logger.App(
                $"Skipping album {release.Id}: host folder holds a second root: '{release.HostFolder}'",
                LogEventLevel.Error
            );
            return Task.CompletedTask;
        }

        if (string.IsNullOrEmpty(release.TitleSort))
            release.TitleSort = release.Name.TitleSort();

        return MusicCatalogImportEdits.StoreAlbumAsync(context, release);
    }

    public Task LinkToReleaseGroup(AlbumReleaseGroup albumReleaseGroup) =>
        MusicCatalogImportEdits.StoreAlbumReleaseGroupAsync(context, albumReleaseGroup);

    public Task LinkToLibrary(AlbumLibrary albumLibrary) =>
        MusicCatalogImportEdits.StoreAlbumLibraryAsync(context, albumLibrary);
}
