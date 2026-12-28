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

using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The age rating in the hero of a set: today's app shows that of a special only when it is one of the viewer's country.</summary>
[Trait("Category", "MediaPages")]
public class TitleSetViewTests
{
    private const string Rating = "PG-13";

    [Theory]
    [InlineData(MediaTypes.SpecialMediaType, Screen.Phone, false, null)]
    [InlineData(MediaTypes.SpecialMediaType, Screen.Tablet, false, null)]
    [InlineData(MediaTypes.SpecialMediaType, Screen.Phone, true, Rating)]
    [InlineData(MediaTypes.SpecialMediaType, Screen.Desktop, false, Rating)]
    [InlineData("collection", Screen.Phone, false, Rating)]
    public void InfoHero_HasTheAgeRatingOfTodaysScreen(
        string kind,
        Screen screen,
        bool isRatedHere,
        string? expected
    )
    {
        TitleSetHead head = new(
            new OverviewCardRow
            {
                Kind = kind,
                Title = "Weekend",
                HaveItems = 2,
                NumberOfItems = 5,
            },
            new TitleSetFacts(2019, 2020, 60, 60, Rating, isRatedHere, Genres: [], Keywords: []),
            Liked: false,
            OnWatchList: false
        );

        NMInfoHero hero = head.ToInfoHero(screen, managerItems: []);

        NMFacts facts = Assert.Single(hero.Info.Select(item => item.Props).OfType<NMFacts>());
        Assert.Equal(expected, facts.Certification);
    }
}
