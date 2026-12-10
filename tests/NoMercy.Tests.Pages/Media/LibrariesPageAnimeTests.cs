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

using NoMercy.Pages.Media.Libraries;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The anime rows of the Rune Libraries page: the kit's group cards, as today's /libraries routes send them.</summary>
[Trait("Category", "Unit")]
public class LibrariesPageAnimeTests
{
    internal static LibrariesPageController PageWithNoAnime(Screen screen, string language)
    {
        LibrariesPageController page = LibrariesPageSlotTests.Overview(screen);
        page.ControllerContext = LibrariesPageSlotTests.ContextFor(screen, language);

        return page;
    }

    [Fact]
    public async Task Anime_IsNoRowWhenTheServerHasNoAnime() =>
        Assert.Empty(await PageWithNoAnime(Screen.Phone, "en").Anime());

    [Fact]
    public void Index_PutsTheAnimeRowsBetweenTheLibrariesAndTheSections()
    {
        Assert.Equal(
            ["HomeCard", "Hero", "Libraries", "Anime", "Sections"],
            typeof(LibrariesPageController)
                .GetMethods()
                .Where(method =>
                    method.GetCustomAttributes(typeof(SlotAttribute), false).Length > 0
                )
                .Select(method => method.Name)
        );
    }
}
