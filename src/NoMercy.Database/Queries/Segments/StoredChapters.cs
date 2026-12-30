// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

namespace NoMercy.Database.Queries.Segments;

public sealed record StoredChapters
{
    public required Ulid VideoFileId { get; init; }
    public required int? MediaId { get; init; }
    public string? ChaptersJson { get; init; }
    public string? LibraryType { get; init; }
    public string? ChaptersFileJson { get; init; }
}
