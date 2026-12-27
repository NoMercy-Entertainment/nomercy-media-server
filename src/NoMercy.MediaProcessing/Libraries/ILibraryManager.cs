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

namespace NoMercy.MediaProcessing.Libraries;

public interface ILibraryManager : IDisposable, IAsyncDisposable
{
    public Task ProcessLibrary(Ulid id, Ulid? folderId = null);

    // True only when every folder of the library was listed.
    public Task<bool> ProcessNewLibraryItems(
        Ulid id,
        Ulid? folderId = null,
        DateTime? changedSince = null
    );
}
