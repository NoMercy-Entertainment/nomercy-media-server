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

namespace NoMercy.Database.Queries.Genres;

/// <summary>One genre as a row of a page names it.</summary>
public sealed record GenreRow
{
    public required int Id { get; init; }
    public required string Name { get; init; }

    /// <summary>The name the genre carries in the database, whatever language <see cref="Name"/> is in.</summary>
    public string Canonical { get; init; } = string.Empty;
}

/// <summary>One genre of the genre list with how many titles it holds and how many can play.</summary>
public sealed record GenreListRow(
    int Id,
    string Name,
    string Canonical,
    int TotalMovies,
    int TotalTvShows,
    int MoviesWithVideo,
    int TvShowsWithVideo
);

/// <summary>One playable title of one genre: three numbers, so the whole list stays thin.</summary>
public sealed record GenreTitle
{
    public required int GenreId { get; init; }
    public required string Kind { get; init; }
    public required int TitleId { get; init; }
}
