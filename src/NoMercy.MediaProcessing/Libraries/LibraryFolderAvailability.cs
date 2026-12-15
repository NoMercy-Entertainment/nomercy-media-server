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

using NoMercy.Database.Models.Libraries;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Libraries;

public sealed class LibraryFolderAvailability(IStorageFactory storageFactory)
    : ILibraryFolderAvailability
{
    public bool IsPresent(Folder folder)
    {
        IStorage storage = storageFactory.For(folder.Id, folder.DriverId, string.Empty);

        return storage.Driver.DirectoryExists(LibraryManager.ResolveScanRoot(storage, folder.Path));
    }
}
