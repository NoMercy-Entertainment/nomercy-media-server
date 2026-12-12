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

/// <summary>The number of titles one page holds is a setting; the library link and the default take follow it.</summary>
public class TitlesPerPageSettingTests : IDisposable
{
    private readonly int _original = RuntimeServerSettings.Current.TitlesPerPage;

    public void Dispose() => RuntimeServerSettings.Current.TitlesPerPage = _original;

    [Fact]
    public void TitlesPerPage_NothingStored_IsTheNamedDefault()
    {
        RuntimeServerSettings fresh = new();

        fresh.TitlesPerPage.Should().Be(RuntimeServerSettings.DefaultTitlesPerPage);
    }

    [Fact]
    public void PageRequestDto_SettingChanged_DefaultTakeFollowsIt()
    {
        RuntimeServerSettings.Current.TitlesPerPage = 40;

        new PageRequestDto().Take.Should().Be(40);
    }

    [Fact]
    public void PageRequestDto_NonPositiveTake_FallsBackToTheSetting()
    {
        RuntimeServerSettings.Current.TitlesPerPage = 40;

        new PageRequestDto { Take = 0 }.Take.Should().Be(40);
    }

    [Fact]
    public void PaginatesByLetter_OneTitleMoreThanTheSetting_IsTrue()
    {
        RuntimeServerSettings.Current.TitlesPerPage = 40;

        LibraryPaging.PaginatesByLetter(41).Should().BeTrue();
        LibraryPaging.PaginatesByLetter(40).Should().BeFalse();
    }

    [Fact]
    public void LinkFor_SettingLowered_LinksTheFirstLetterAtTheNewLimit()
    {
        RuntimeServerSettings.Current.TitlesPerPage = 40;
        Ulid libraryId = Ulid.NewUlid();

        LibraryPaging.LinkFor(libraryId, 41).ToString().Should().Be($"/libraries/{libraryId}/letter/A");
    }
}
