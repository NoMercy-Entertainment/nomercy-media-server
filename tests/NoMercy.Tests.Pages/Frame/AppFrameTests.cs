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

using NoMercy.Pages.Frame;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Frame;

[Trait("Category", "Unit")]
public sealed class AppFrameTests
{
    // Today's web frame routes (Navbar.vue, Sidebar.vue, ProfileMenu.vue, BottomBar.vue, 2026-12-10).
    private static readonly string[] WebFrameRoutes =
    [
        "/home",
        "/search",
        "/libraries",
        "/music/start",
        "/physical-media",
        "/collection",
        "/specials",
        "/genres",
        "/favorites",
        "/lists",
        "/music/artists",
        "/music/albums",
        "/music/genres",
        "/music/tracks",
        "/preferences/display",
        "/preferences/playback",
        "/preferences/devices",
        "/preferences/notifications",
        "/dashboard/system",
        "/dashboard/configuration",
        "/dashboard/users",
        "/dashboard/libraries",
        "/dashboard/storage",
        "/dashboard/storage/usage",
        "/dashboard/specials",
        "/dashboard/recommendations/movies",
        "/dashboard/ripper",
        "/dashboard/incomplete-encodes",
        "/dashboard/activity",
        "/dashboard/devices",
        "/dashboard/live-sessions",
        "/dashboard/logs",
        "/dashboard/notifications",
        "/dashboard/inbox",
        "/dashboard/intake",
        "/dashboard/encoding-history",
        "/dashboard/encoderprofiles",
        "/dashboard/content-analysis",
        "/dashboard/distribution",
        "/dashboard/reclaim",
        "/dashboard/hardware",
        "/dashboard/plugins",
        "/dashboard/security",
        "/setup/select-servers",
    ];

    private static FrameFacts Facts(FrameViewer viewer, bool opticalAccess = false) =>
        new(
            viewer,
            opticalAccess,
            [
                new("01MOVIES", "Movies", "movie", 1),
                new("01SHOWS", "Shows", "tv", 2),
                new("01MUSIC", "Music", "music", 3),
            ],
            HasAnime: true,
            HasPlayableDisc: true,
            HasDiscDrive: true,
            DistributedEncoding: true,
            [
                new("radio", "music", "Radio", "radio", "/plugins/01RADIO/stations"),
                new("mix", "music", "Mix", "radio", "/plugins/01RADIO/mix", "home-row"),
            ]
        );

    private static List<string> RoutesOf(FrameAnswer frame) =>
        [.. frame.Sections.SelectMany(section => section.Entries).Select(entry => entry.Route)];

    [Fact]
    public void Owner_gets_every_entry_of_todays_web_frame()
    {
        FrameAnswer frame = AppFrame.Build(Facts(FrameViewer.Owner), [], Screen.Desktop);

        RoutesOf(frame).Should().Contain(WebFrameRoutes);
        RoutesOf(frame)
            .Should()
            .Contain(["/libraries/01MOVIES", "/libraries/01SHOWS", "/plugins/01RADIO/stations"]);
    }

    [Fact]
    public void A_plugin_entry_says_where_it_asks_to_be_drawn()
    {
        FrameAnswer frame = AppFrame.Build(Facts(FrameViewer.User), [], Screen.Phone);

        Dictionary<string, string?> slots = frame
            .Sections.Single(section => section.Id == "music")
            .Entries.ToDictionary(entry => entry.Id, entry => entry.Slot);

        slots["mix"].Should().Be("home-row");
        slots["radio"].Should().BeNull();
    }

    [Fact]
    public void No_dashboard_or_disc_page_is_listed_so_the_apps_keep_their_own()
    {
        List<string> pages =
        [
            "/dashboard",
            "/dashboard/system",
            "/home",
            "/physical-media",
            "/tv/{id}",
        ];

        FrameAnswer frame = AppFrame.Build(Facts(FrameViewer.Owner), pages, Screen.Phone);

        frame.Routes.Should().Equal("/home", "/tv/{id}");
    }

    [Fact]
    public void Manager_gets_the_same_frame_as_the_owner()
    {
        FrameAnswer owner = AppFrame.Build(Facts(FrameViewer.Owner), [], Screen.Desktop);
        FrameAnswer manager = AppFrame.Build(Facts(FrameViewer.Manager), [], Screen.Desktop);

        manager.Version.Should().Be(owner.Version);
    }

    [Fact]
    public void User_gets_no_dashboard_and_no_disc_entry()
    {
        List<string> routes = RoutesOf(AppFrame.Build(Facts(FrameViewer.User), [], Screen.Desktop));

        routes
            .Should()
            .NotContain(route => route.StartsWith("/dashboard") || route.StartsWith("/settings"));
        routes.Should().NotContain("/physical-media");
        routes
            .Should()
            .Contain(["/home", "/preferences/display", "/music/start", "/setup/select-servers"]);
    }

    // Today's menu has no activity entry; the page keeps its own address.
    [Theory]
    [InlineData(FrameViewer.Owner)]
    [InlineData(FrameViewer.User)]
    [InlineData(FrameViewer.Guest)]
    public void Profile_menu_has_no_activity_entry(FrameViewer viewer)
    {
        FrameSection profile = AppFrame
            .Build(Facts(viewer), [], Screen.Desktop)
            .Sections.Single(s => s.Id == "profile");

        profile.Entries.Select(e => e.Route).Should().NotContain("/activity");
    }

    [Fact]
    public void User_with_optical_access_gets_the_disc_entry()
    {
        RoutesOf(AppFrame.Build(Facts(FrameViewer.User, opticalAccess: true), [], Screen.Desktop))
            .Should()
            .Contain("/physical-media");
    }

    [Fact]
    public void Guest_gets_no_dashboard_and_no_preferences()
    {
        List<string> routes = RoutesOf(
            AppFrame.Build(Facts(FrameViewer.Guest), [], Screen.Desktop)
        );

        routes
            .Should()
            .NotContain(route =>
                route.StartsWith("/dashboard") || route.StartsWith("/preferences")
            );
        routes.Should().Contain(["/home", "/libraries/01MOVIES"]);
    }

    [Fact]
    public void Disc_entry_goes_with_the_drive()
    {
        FrameFacts withDisc = Facts(FrameViewer.Owner);
        FrameFacts withoutDisc = withDisc with { HasPlayableDisc = false };

        RoutesOf(AppFrame.Build(withoutDisc, [], Screen.Desktop))
            .Should()
            .NotContain("/physical-media");
        AppFrame
            .Build(withoutDisc, [], Screen.Desktop)
            .Version.Should()
            .NotBe(AppFrame.Build(withDisc, [], Screen.Desktop).Version);
    }

    [Fact]
    public void Ripper_entry_shows_only_when_the_server_reaches_a_disc_drive()
    {
        FrameFacts withDrive = Facts(FrameViewer.Owner) with { HasPlayableDisc = false };
        FrameFacts withoutDrive = withDrive with { HasDiscDrive = false };

        RoutesOf(AppFrame.Build(withDrive, [], Screen.Desktop))
            .Should()
            .Contain("/dashboard/ripper");
        RoutesOf(AppFrame.Build(withoutDrive, [], Screen.Desktop))
            .Should()
            .NotContain("/dashboard/ripper");
        AppFrame
            .Build(withoutDrive, [], Screen.Desktop)
            .Version.Should()
            .NotBe(AppFrame.Build(withDrive, [], Screen.Desktop).Version);
    }

    // The icon each menu shows today: the desktop navbar the double note, every other menu the note pair.
    [Theory]
    [InlineData(Screen.Desktop, "noteDouble")]
    [InlineData(Screen.Phone, "noteEighthPair")]
    [InlineData(Screen.Tablet, "noteEighthPair")]
    [InlineData(Screen.Tv, "noteEighthPair")]
    public void Music_entry_carries_the_icon_of_the_screens_own_menu(Screen screen, string icon)
    {
        FrameAnswer frame = AppFrame.Build(Facts(FrameViewer.Owner), [], screen);

        frame
            .Sections.SelectMany(section => section.Entries)
            .Single(entry => entry.Id == "music")
            .Icon.Should()
            .Be(icon);
    }

    [Fact]
    public void No_music_library_means_no_music_entries()
    {
        FrameFacts facts = Facts(FrameViewer.Owner) with
        {
            Libraries = [new("01MOVIES", "Movies", "movie", 1)],
        };

        RoutesOf(AppFrame.Build(facts, [], Screen.Desktop))
            .Should()
            .NotContain(route => route.StartsWith("/music"));
    }

    [Theory]
    [InlineData("pages/home", "/home")]
    [InlineData(
        "pages/libraries/{libraryId}/letter/{letter}",
        "/libraries/{libraryId}/letter/{letter}"
    )]
    [InlineData("/pages/libraries/", "/libraries")]
    public void App_route_is_the_page_route_without_its_pages_prefix(
        string pageRoute,
        string appRoute
    )
    {
        AppFrame.AppRouteOf(pageRoute).Should().Be(appRoute);
    }

    [Fact]
    public void A_page_route_with_a_choice_gives_one_app_route_per_choice()
    {
        AppFrame
            .AppRoutesOf("pages/{kind:regex(^(movie|tv)$)}/{id}")
            .Should()
            .Equal("/movie/{id}", "/tv/{id}");
        AppFrame.AppRoutesOf("pages/home").Should().Equal("/home");
    }

    [Fact]
    public void Routes_hold_every_page_route_once_and_no_plugin_route()
    {
        FrameAnswer frame = AppFrame.Build(
            Facts(FrameViewer.User),
            ["/libraries/{id}", "/home", "/home"],
            Screen.Desktop
        );

        frame.Routes.Should().Equal("/home", "/libraries/{id}");
    }

    // Each screen class gets only the kit bars made for it; a tablet and a cast screen keep the app's own frame.
    [Theory]
    [InlineData(Screen.Tv, new[] { "NMTvMenu" })]
    [InlineData(Screen.Phone, new[] { "NMBottomBar" })]
    [InlineData(Screen.Desktop, new[] { "NMNavbar", "NMSidebar" })]
    [InlineData(Screen.Tablet, new string[0])]
    [InlineData(Screen.Cast, new string[0])]
    public void The_frame_holds_only_the_kit_bars_of_the_screen_that_asks(
        Screen screen,
        string[] bars
    )
    {
        FrameAnswer frame = AppFrame.Build(Facts(FrameViewer.Owner), [], screen);

        frame.Components.Should().Equal(bars);
    }

    [Fact]
    public void The_version_differs_between_two_screens_with_other_bars()
    {
        FrameAnswer phone = AppFrame.Build(Facts(FrameViewer.Owner), [], Screen.Phone);
        FrameAnswer tv = AppFrame.Build(Facts(FrameViewer.Owner), [], Screen.Tv);

        phone.Version.Should().NotBe(tv.Version);
    }
}
