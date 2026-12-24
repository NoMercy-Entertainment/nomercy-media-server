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

using System.Reflection;
using NoMercy.Pages.Frame;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Frame;

[Trait("Category", "Unit")]
public sealed class PageRouteListTests
{
    // The path an app opens each screen at. A page that moves away from its path is no longer found by the apps.
    private static readonly string[] AppRoutes =
    [
        "/activity",
        "/anime/demographics",
        "/anime/demographics/{id}",
        "/anime/seasons",
        "/anime/seasons/{id}",
        "/anime/themes",
        "/anime/themes/{id}",
        "/collection",
        "/collection/{id}",
        "/collection/{id}/watch",
        "/dashboard",
        "/dashboard/activity",
        "/dashboard/backups",
        "/dashboard/configuration",
        "/dashboard/content-analysis",
        "/dashboard/devices",
        "/dashboard/devices/{deviceId}",
        "/dashboard/distribution",
        "/dashboard/encoderprofiles",
        "/dashboard/encoderprofiles/{id}",
        "/dashboard/encoding",
        "/dashboard/encoding-history",
        "/dashboard/hardware",
        "/dashboard/inbox",
        "/dashboard/inbox/{id}",
        "/dashboard/incomplete-encodes",
        "/dashboard/intake",
        "/dashboard/jobs",
        "/dashboard/libraries",
        "/dashboard/libraries/{libraryId}",
        "/dashboard/live-sessions",
        "/dashboard/logs",
        "/dashboard/notifications",
        "/dashboard/notifications/{id}",
        "/dashboard/plugins",
        "/dashboard/plugins/catalogue",
        "/dashboard/plugins/lan-devices",
        "/dashboard/plugins/manage/{id}",
        "/dashboard/plugins/quotas",
        "/dashboard/plugins/repositories",
        "/dashboard/plugins/user-data",
        "/dashboard/reclaim",
        "/dashboard/recommendations/diagnostics",
        "/dashboard/recommendations/{type}",
        "/dashboard/recommendations/{type}/{id}",
        "/dashboard/ripper",
        "/dashboard/security",
        "/dashboard/specials",
        "/dashboard/specials/{id}",
        "/dashboard/storage",
        "/dashboard/storage/usage",
        "/dashboard/system",
        "/dashboard/users",
        "/dashboard/users/{userId}",
        "/favorites",
        "/genres",
        "/genres/{id}",
        "/home",
        "/libraries",
        "/libraries/{libraryId}",
        "/libraries/{libraryId}/letter/{letter}",
        "/lists",
        "/lists/{id}",
        "/movie/{id}",
        "/movie/{id}/watch",
        "/music/albums/letter/{letter}",
        "/music/albums/{id}",
        "/music/artists/letter/{letter}",
        "/music/artists/{id}",
        "/music/genres",
        "/music/genres/letter/{letter}",
        "/music/genres/{id}",
        "/music/playlists",
        "/music/playlists/{id}",
        "/music/start",
        "/music/tracks",
        "/mylist",
        "/person",
        "/person/{id}",
        "/physical-media",
        "/recommendations/anime",
        "/recommendations/movies",
        "/recommendations/tv",
        "/search/{id}",
        "/specials",
        "/specials/{id}",
        "/specials/{id}/watch",
        "/tv/{id}",
        "/tv/{id}/missing",
        "/tv/{id}/watch",
    ];

    [Fact]
    public void The_frame_lists_every_page_under_the_path_the_apps_open_it_at()
    {
        List<string> routes =
        [
            .. typeof(AppFrame)
                .Assembly.GetTypes()
                .Select(type => type.GetCustomAttribute<PageAttribute>())
                .OfType<PageAttribute>()
                .SelectMany(page => AppFrame.AppRoutesOf(page.Route))
                .Order(StringComparer.Ordinal),
        ];

        routes.Should().Equal(AppRoutes);
    }
}
