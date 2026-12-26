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

using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media;
using NoMercy.Pages.Media.Home;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A client that names its random order gets the same cards for as long as it sends that name.</summary>
[Trait("Category", "Home")]
[Collection(SeededTests.Name)]
public class RowOrderTests
{
    private static readonly Guid User = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    private static readonly string[] Names =
    [
        .. Enumerable.Range(1, 12).Select(number => $"order-{number}"),
    ];

    private static int[] Row(Guid user, string? name, int cards = 36, string place = "row") =>
        [
            .. new RowOrder(user, name).Sort(place, Enumerable.Range(1, cards), card =>
                card.ToString()
            ),
        ];

    [Fact]
    public void TheSameName_GivesTheSameOrder() => Assert.Equal(Row(User, "one"), Row(User, "one"));

    [Fact]
    public void AnotherName_AnotherUserOrAnotherRow_GivesAnotherOrder()
    {
        Assert.NotEqual(Row(User, "one"), Row(User, "two"));
        Assert.NotEqual(Row(User, "one"), Row(Other, "one"));
        Assert.NotEqual(Row(User, "one"), Row(User, "one", place: "other row"));
    }

    [Fact]
    public void ANewCard_LeavesTheOthersInTheirOrder() =>
        Assert.Equal(Row(User, "one"), Row(User, "one", cards: 37).Where(card => card != 37));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void WithoutAName_EachLoadIsRandom(string? name)
    {
        Assert.NotEqual(Row(User, name), Row(User, name));
        Assert.Null(new RowOrder(User, name).Seed);
    }

    [Fact]
    public void TheTestSeed_StillGivesTheOrderOfTheOldRoutes() =>
        SeededTests.With(7, () =>
            Assert.Equal(Enumerable.Range(1, 36).Randomize(), Row(User, "one"))
        );

    [Fact]
    public async Task TheHomeCard_AndTheRowsBelowIt_StayWhileTheNameStays()
    {
        async Task<(string? Card, string Rows)> Load(string name)
        {
            HomePageController page = HomePageSlotTests.PageFor(
                Screen.Desktop,
                over: PageDatabases.GenreOrder
            );
            page.Request.Headers[RowOrder.Header] = name;
            IEnumerable<NMCarousel> rows = await page.Genres();

            return (
                (await page.HomeCard())?.Link,
                string.Join(' ', rows.SelectMany(row => row.Items).Select(LinkOf))
            );
        }

        foreach (string name in Names)
            Assert.Equal(await Load(name), await Load(name));

        Assert.NotEqual((await Load(Names[0])).Rows, (await Load(Names[1])).Rows);
        Assert.True((await CardsOf(async name => (await Load(name)).Card)).Count > 1);
    }

    [Fact]
    public async Task TheLibrariesCard_StaysWhileTheNameStays()
    {
        using BudgetDatabase database = new(movies: 9, shows: 7);

        async Task<string?> Load(string name)
        {
            LibrariesPageController page = LibrariesPageSlotTests.Overview(
                Screen.Desktop,
                database
            );
            page.Request.Headers[RowOrder.Header] = name;

            return (await page.HomeCard())?.Link;
        }

        foreach (string name in Names)
            Assert.Equal(await Load(name), await Load(name));

        Assert.True((await CardsOf(Load)).Count > 1);
    }

    private static string? LinkOf(ComponentData item) => Assert.IsType<NMCard>(item.Props).Link;

    private static async Task<HashSet<string?>> CardsOf(Func<string, Task<string?>> load)
    {
        HashSet<string?> cards = [];
        foreach (string name in Names)
            cards.Add(await load(name));

        return cards;
    }
}
