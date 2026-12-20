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

using NoMercy.NmSystem.Information;
using NoMercy.Storage;

namespace NoMercy.Database.Queries.Music;

/// <summary>Answers whether a music cover file is in the artwork store it is given.</summary>
public sealed class MusicCoverPresence(IStorage storage)
{
    /// <param name="cover">A stored cover name ("/a.jpg") or a bare file name.</param>
    public Task<bool> IsStoredAsync(string cover) =>
        storage.ExistsAsync(
            Path.Combine(AppFiles.MusicImagesPath, Path.GetFileName(cover)),
            CancellationToken.None
        );
}
