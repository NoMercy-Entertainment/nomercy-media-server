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

namespace NoMercy.Database.Queries.Titles;

/// <summary>
/// One movie or show as a kit card draws it: scalars only, so a list of rows never multiplies
/// in SQL. Movies and shows share the shape, so one query can list both in title order.
/// </summary>
public sealed record TitleCardRow
{
    public required string Kind { get; init; }
    public required int Id { get; init; }
    public required string Title { get; init; }
    public required string TitleSort { get; init; }
    public string? Overview { get; init; }
    public string? Poster { get; init; }
    public string? Backdrop { get; init; }
    public string? Logo { get; init; }
    public string? ColorPalette { get; init; }
    public required int HaveItems { get; init; }
    public required int NumberOfItems { get; init; }

    // Set only by a placed row (TitleShapes.Placed), for rows grouped per library.
    public Ulid? LibraryId { get; init; }
    public DateTime? Added { get; init; }
}
