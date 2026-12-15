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

/// <summary>One library as the app menu lists it; a library without an order sorts as 0.</summary>
public sealed record LibraryMenuRow(Ulid Id, string Title, string Type, int Order);

public static class LibraryShapes
{
    private const int UnorderedPlace = 0;

    public static readonly Expression<Func<Library, LibraryMenuRow>> AsMenuRow = library =>
        new LibraryMenuRow(library.Id, library.Title, library.Type, library.Order ?? UnorderedPlace);

    // The title count reads the join tables, as today's GetLibraryItemCountsAsync does.
    public static readonly Expression<Func<Library, LibraryRow>> AsRow = library => new LibraryRow
    {
        Id = library.Id,
        Title = library.Title,
        Type = library.Type,
        Titles = library.LibraryMovies.Count + library.LibraryTvs.Count,
    };
}
