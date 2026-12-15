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

using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Titles;

/// <summary>
/// One movie or show as a kit card draws it: scalars only, so a list of rows never multiplies
/// in SQL. Movies and shows share the shape, so one query can list both in title order.
/// </summary>
public sealed record TitleCardRow : CardFace
{
    public required string Kind { get; init; }
    public required int Id { get; init; }
    public required string TitleSort { get; init; }

    // Set only by a placed row (TitleShapes.Placed), for rows grouped per library.
    public Ulid? LibraryId { get; init; }
    public DateTime? Added { get; init; }

    // Set only by a played row (TitleShapes.Played), for continue watching.
    public string? LastPlayed { get; init; }
}
