// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

namespace NoMercy.Database.Queries.VideoFiles;

public sealed record VideoFileScanRow(
    string HostFolder,
    string Filename,
    string Share,
    int? MovieId,
    int? EpisodeId,
    string? MovieTitle,
    string? ShowTitle,
    string? ShowMediaType,
    int? SeasonNumber,
    int? EpisodeNumber
);
