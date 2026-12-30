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

using NoMercy.Api.Middleware;
using NoMercy.Database.Models.Media;
using NoMercy.Storage;

namespace NoMercy.Api.Services.Video;

/// <summary>Finds the storage that can open a library file, and the path of the file on it.</summary>
public sealed class LibraryFileLocator(
    IStorage storage,
    IServedFolderRegistry? servedFolders = null,
    IStorageFactory? storageFactory = null
)
{
    // A library file's HostFolder is a driver-scope key, not a path the plain local
    // storage can open; read through the folder's own driver, as the static serve does.
    public (IStorage Storage, string Path) Locate(VideoFile file)
    {
        if (
            servedFolders is not null
            && storageFactory is not null
            && Ulid.TryParse(file.Share, out Ulid folderId)
            && servedFolders.TryGet(folderId, out FolderRef folderRef)
        )
            return (
                storageFactory.For(folderId, folderRef.DriverId, folderRef.SubPath),
                $"{file.Folder}{file.Filename}".TrimStart('/')
            );

        return (storage, storage.CombinePath(file.HostFolder, file.Filename));
    }
}
