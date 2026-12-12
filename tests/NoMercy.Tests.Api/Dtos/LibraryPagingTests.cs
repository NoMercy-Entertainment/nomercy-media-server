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

using NoMercy.Api.DTOs.Media;
using NoMercy.NmSystem.Configuration;
using Xunit;

namespace NoMercy.Tests.Api.Dtos;

/// <summary>
/// The library list, the home carousels and the mobile overview card all take
/// their link from LibraryPaging, so one rule covers every client.
/// </summary>
public class LibraryPagingTests
{
    private static readonly int OnePage = RuntimeServerSettings.Current.TitlesPerPage;

    [Fact]
    public void TitlesPerPage_IsTheDefaultTake_SoAFullPageNeverCutsATitle()
    {
        PageRequestDto request = new();

        RuntimeServerSettings.Current.TitlesPerPage.Should().Be(request.Take);
    }

    [Fact]
    public void LinkFor_OneTitleMoreThanOnePageHolds_LinksTheFirstLetter()
    {
        Ulid libraryId = Ulid.NewUlid();

        Uri link = LibraryPaging.LinkFor(libraryId, OnePage + 1);

        link.ToString().Should().Be($"/libraries/{libraryId}/letter/A");
    }

    [Fact]
    public void LinkFor_ExactlyOnePageOfTitles_LinksTheLibrary()
    {
        Ulid libraryId = Ulid.NewUlid();

        Uri link = LibraryPaging.LinkFor(libraryId, OnePage);

        link.ToString().Should().Be($"/libraries/{libraryId}");
    }

    [Fact]
    public void LinkFor_EmptyLibrary_LinksTheLibrary()
    {
        Ulid libraryId = Ulid.NewUlid();

        Uri link = LibraryPaging.LinkFor(libraryId, 0);

        link.ToString().Should().Be($"/libraries/{libraryId}");
    }

    [Theory]
    [InlineData(0, "auto")]
    [InlineData(RuntimeServerSettings.DefaultTitlesPerPage, "auto")]
    [InlineData(RuntimeServerSettings.DefaultTitlesPerPage + 1, "letter")]
    [InlineData(RuntimeServerSettings.DefaultTitlesPerPage * 3, "letter")]
    public void PaginationFor_TitleCount_NamesTheMode(int titleCount, string expected)
    {
        LibraryPaging.PaginationFor(titleCount).Should().Be(expected);
    }
}
