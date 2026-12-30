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

public sealed record SegmentSourceFile
{
    public required Ulid Id { get; init; }
    public int? EpisodeId { get; init; }
    public int? MovieId { get; init; }
    public required string Share { get; init; }
    public required string HostFolder { get; init; }
    public required string Filename { get; init; }
    public required string Languages { get; init; }
    public string? Duration { get; init; }
}
