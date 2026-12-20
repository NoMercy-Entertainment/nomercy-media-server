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

/// <summary>Answers whether a music cover file is in the artwork store; set once at startup.</summary>
public static class MusicCoverPresence
{
    private static IStorage? _storage;

    public static void Initialize(IStorage storage)
    {
        _storage = storage;
    }

    public static Task<bool> IsStored(string fileName) =>
        Storage.ExistsAsync(
            Path.Combine(AppFiles.MusicImagesPath, fileName),
            CancellationToken.None
        );

    private static IStorage Storage =>
        _storage
        ?? throw new InvalidOperationException(
            "MusicCoverPresence has not been initialized. Call MusicCoverPresence.Initialize() at startup."
        );
}
