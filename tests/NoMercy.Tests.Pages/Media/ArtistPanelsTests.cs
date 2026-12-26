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

using FluentAssertions;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The banner and the tabs an artist has on a desktop.</summary>
[Trait("Category", "Music")]
public class ArtistPanelsTests
{
    private static readonly MusicDetailQueries Queries = new(MusicDetailDatabases.Music);

    private static ArtistPageController Page() =>
        new(Queries) { ControllerContext = PageDatabases.ContextFor(Screen.Desktop) };

    private static async Task<List<NMContainer>> PanelsOf(Guid artist)
    {
        NMTabPanels? tabs = await Page().Panels(artist.ToString());

        return [.. (tabs?.Items ?? []).Select(item => item.Props).OfType<NMContainer>()];
    }

    private static List<TPart> PartsOf<TPart>(NMContainer container)
        where TPart : IComponent =>
        [
            .. container.Items.SelectMany(item =>
                item.Props switch
                {
                    TPart part => [part],
                    NMContainer inner => PartsOf<TPart>(inner),
                    _ => (IEnumerable<TPart>)[],
                }
            ),
        ];

    [Fact]
    public async Task Banner_HasTheWidePictureAndTheButtonsOfTheList()
    {
        NMMusicHead banner = Assert.IsType<NMMusicHead>(
            await Page().Banner(MusicDetailDatabases.MainArtist.ToString())
        );

        banner.Layout.Should().Be("banner");
        banner.Cover.Should().EndWith("/aria-wide.jpg");
        (banner.Actions ?? []).Select(action => action.Id).Should().StartWith("music.list.play");
    }

    [Fact]
    public async Task Banner_GivesEveryButtonAnIcon()
    {
        NMMusicHead banner = Assert.IsType<NMMusicHead>(
            await Page().Banner(MusicDetailDatabases.MainArtist.ToString())
        );

        (banner.Actions ?? []).Should().NotBeEmpty().And.OnlyContain(action => action.Icon != null);
    }

    [Fact]
    public async Task Banner_OfAnUnknownArtist_IsNothing()
    {
        (await Page().Banner(Guid.NewGuid().ToString())).Should().BeNull();
    }

    [Fact]
    public async Task Panels_LeaveOutTheTabsWithNothingInThem()
    {
        List<NMContainer> main = await PanelsOf(MusicDetailDatabases.MainArtist);
        List<NMContainer> other = await PanelsOf(MusicDetailDatabases.OtherArtist);

        main.Select(panel => panel.Title?.Key)
            .Should()
            .Equal("nav.home", "nav.albums", "music.featured", "music.playlists", "music.about");
        other.Select(panel => panel.Title?.Key).Should().NotContain("music.playlists");
    }

    [Fact]
    public async Task Home_ListsTheLikedTracksAboveAllTracks()
    {
        List<NMContainer> panels = await PanelsOf(MusicDetailDatabases.MainArtist);

        List<NMTrackList> lists = PartsOf<NMTrackList>(panels[0]);

        lists
            .Select(list => (list.Title?.Key, list.Items.Count))
            .Should()
            .Equal(("music.your_most_played", 1), ("music.all_songs", 4));
    }

    [Fact]
    public async Task EveryPanel_LinksTheGenresAndTheGuests()
    {
        List<NMContainer> panels = await PanelsOf(MusicDetailDatabases.MainArtist);

        panels
            .Select(panel => PartsOf<NMTags>(panel).Select(tags => tags.Layout))
            .Should()
            .NotBeEmpty()
            .And.AllSatisfy(layouts => layouts.Should().Equal("pills", "faces"));
    }
}
