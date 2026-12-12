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

using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Api.DTOs.Media;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.NmSystem.Configuration;
using Xunit;

namespace NoMercy.Tests.Api.Dtos;

/// <summary>
/// A library with more titles than one page holds must switch to letter pages;
/// it was cut at one page with no letters until 500 titles.
/// </summary>
public class LibrariesResponseItemDtoPaginationTests
{
    private static readonly int OnePage = RuntimeServerSettings.Current.TitlesPerPage;

    private static Library BuildLibrary(int movieCount, int tvCount)
    {
        Ulid libraryId = Ulid.NewUlid();

        return new()
        {
            Id = libraryId,
            Title = "Anime",
            Type = "tv",
            LibraryMovies = Enumerable
                .Range(1, movieCount)
                .Select(movieId => new LibraryMovie(libraryId, movieId))
                .ToList(),
            LibraryTvs = Enumerable
                .Range(1, tvCount)
                .Select(tvId => new LibraryTv { LibraryId = libraryId, TvId = tvId })
                .ToList(),
        };
    }

    [Fact]
    public void Constructor_OneTitleMoreThanOnePageHolds_PaginatesByLetter()
    {
        Library library = BuildLibrary(movieCount: 0, tvCount: OnePage + 1);

        LibrariesResponseItemDto dto = new(library);

        dto.Pagination.Should().Be("letter");
        dto.Link.ToString().Should().Be($"/libraries/{library.Id}/letter/A");
    }

    [Fact]
    public void Constructor_MoviesAndShowsTogetherMoreThanOnePageHolds_PaginatesByLetter()
    {
        Library library = BuildLibrary(movieCount: OnePage - 1, tvCount: 2);

        LibrariesResponseItemDto dto = new(library);

        dto.Pagination.Should().Be("letter");
    }

    [Fact]
    public void Constructor_ExactlyOnePageOfTitles_StaysOnePage()
    {
        Library library = BuildLibrary(movieCount: 0, tvCount: OnePage);

        LibrariesResponseItemDto dto = new(library);

        dto.Pagination.Should().Be("auto");
        dto.Link.ToString().Should().Be($"/libraries/{library.Id}");
    }
}
