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

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>The words and the item type one kind of title uses in its responses and events.</summary>
public sealed record TitleKind(string Plural, string Singular, string ItemType)
{
    public static readonly TitleKind Movie = new("movies", "Movie", "movie");
    public static readonly TitleKind TvShow = new("tv shows", "Tv show", "tv");
    public static readonly TitleKind Collection = new("collections", "Collection", "collection");

    public string NotFound => $"{Singular} not found";
}
