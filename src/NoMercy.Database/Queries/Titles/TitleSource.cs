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

namespace NoMercy.Database.Queries.Titles;

/// <summary>A movie or show before it is a card: one shape, so one brick writes the card of both.</summary>
internal sealed class TitleSource
{
    public required string Kind { get; init; }
    public required int Id { get; init; }
    public required string Title { get; init; }
    public required string TitleSort { get; init; }
    public string? Overview { get; init; }
    public IEnumerable<Translation> Translations { get; init; } = [];
    public IEnumerable<Image> Images { get; init; } = [];
    public string? Poster { get; init; }
    public string? Backdrop { get; init; }
    public string? Palette { get; init; }
    public required int HaveItems { get; init; }
    public required int NumberOfItems { get; init; }
    public required Ulid LibraryId { get; init; }
    public required DateTime CreatedAt { get; init; }
}
