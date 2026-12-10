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

using System.Linq.Expressions;
using NoMercy.Database.Models.Libraries;

namespace NoMercy.Database.Queries.Libraries;

/// <summary>One library as a page row lists it: its name, its kind and how many titles it holds.</summary>
public sealed record LibraryRow
{
    public required Ulid Id { get; init; }
    public required string Title { get; init; }
    public required string Type { get; init; }
    public required int Titles { get; init; }
}

public static class LibraryShapes
{
    // The title count reads the join tables, as today's GetLibraryItemCountsAsync does.
    public static readonly Expression<Func<Library, LibraryRow>> AsRow = library => new LibraryRow
    {
        Id = library.Id,
        Title = library.Title,
        Type = library.Type,
        Titles = library.LibraryMovies.Count + library.LibraryTvs.Count,
    };
}
