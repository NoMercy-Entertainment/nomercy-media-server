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

using NoMercy.Database.Models.Media;

namespace NoMercy.Data.Repositories;

public interface IOfferFileRepository
{
    /// <summary>These files and the other playable files of their movies and episodes, with metadata, the newest first.</summary>
    Task<List<VideoFile>> ListItemFilesAsync(
        IReadOnlyCollection<Ulid> ids,
        CancellationToken ct = default
    );
}
