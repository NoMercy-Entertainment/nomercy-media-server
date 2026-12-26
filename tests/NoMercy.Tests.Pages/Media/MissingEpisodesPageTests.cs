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

using NoMercy.Database;
using NoMercy.Database.Models.TvShows;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Info;
using NoMercy.Problems;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The page behind "Show missing episodes" in the menu of a show.</summary>
[Trait("Category", "MediaPages")]
public sealed class MissingEpisodesPageTests
{
    // The first show misses its second episode; the second show has a file of both.
    internal const int ShowId = 2001;
    private const int CompleteShowId = 2002;

    internal static readonly BudgetDatabase Source = new(movies: 0, shows: 2, extra: Seed);

    private static void Seed(MediaContext context)
    {
        context.Seasons.AddRange(SeasonOf(ShowId, 1), SeasonOf(ShowId, 2));
        context.Seasons.Add(SeasonOf(CompleteShowId, 1));
        context.VideoFiles.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                EpisodeId = CompleteShowId * 10 + 1,
                Folder = "/s",
                HostFolder = "/s",
                Filename = "second.mkv",
                Languages = "en",
                Quality = "1080p",
                Share = "s",
            }
        );
    }

    private static Season SeasonOf(int show, int number) =>
        new()
        {
            Id = show * 10 + number,
            TvId = show,
            SeasonNumber = number,
            Title = $"Season {number}",
        };

    private static MissingEpisodesPageController Page => InfoPages.MissingOn(Source);

    [Fact]
    public async Task Seasons_HoldOnlyTheEpisodesWithoutAFile()
    {
        NMRowPicker? picker = await Page.Seasons($"{ShowId}");

        NMCarousel season = Assert.IsType<NMCarousel>(Assert.Single(picker?.Rows ?? []).Props);
        NMEpisodeCard episode = Assert.IsType<NMEpisodeCard>(Assert.Single(season.Items).Props);
        Assert.Equal("1 - Season 1", season.Title?.Key);
        Assert.Equal(("Two", true), (episode.Name, episode.Unavailable));
    }

    [Fact]
    public async Task NothingToShow_IsEmptyWhileAnEpisodeIsMissing() =>
        Assert.Null(await Page.NothingToShow($"{ShowId}"));

    [Fact]
    public async Task ACompleteShow_SaysThatNothingIsMissing()
    {
        string id = $"{CompleteShowId}";

        Assert.Null(await Page.Seasons(id));
        Assert.Equal("info.no_missing_episodes", (await Page.NothingToShow(id))?.Title?.Key);
    }

    [Fact]
    public async Task Title_NamesThePageOfAHeldShow() =>
        Assert.Equal("info.missing_episodes", (await Page.Title($"{ShowId}")).Title?.Key);

    [Fact]
    public async Task AShowTheServerDoesNotHold_IsNotFound()
    {
        await Assert.ThrowsAsync<ServerError>(() => Page.Title("999999"));
        await Assert.ThrowsAsync<ServerError>(() => Page.Seasons("999999"));
    }
}
