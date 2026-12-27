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

using NoMercyQueue.Core.Progress;

namespace NoMercy.MediaProcessing.Libraries;

public interface ILibraryManager : IDisposable, IAsyncDisposable
{
    public Task ProcessLibrary(Ulid id, Ulid? folderId = null, IJobProgress? progress = null);

    public Task ProcessNewLibraryItems(
        Ulid id,
        Ulid? folderId = null,
        IJobProgress? progress = null,
        bool newItemsOnly = false
    );
}
