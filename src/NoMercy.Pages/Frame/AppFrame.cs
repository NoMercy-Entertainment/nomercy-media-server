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

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NoMercy.Rune;

namespace NoMercy.Pages.Frame;

/// <summary>Builds the frame for one user from the facts. Pure: the same facts give the same frame.</summary>
public static class AppFrame
{
    public const string LibraryData = "Library";
    public const string PluginData = "Plugin";
    public const string OpticalDriveData = "OpticalDrive";

    /// <summary>The data changes that make an app fetch the frame again.</summary>
    public static readonly IReadOnlyList<string> UpdateOn =
    [
        LibraryData,
        PluginData,
        OpticalDriveData,
    ];

    public static FrameAnswer Build(
        FrameFacts facts,
        IReadOnlyList<string> pageRoutes,
        Screen screen
    )
    {
        List<FrameSection> sections = [Main(facts), Library(facts)];

        if (HasMusic(facts))
            sections.Add(Music(facts));

        if (facts.Viewer != FrameViewer.Guest)
            sections.Add(Preferences());

        if (MayManage(facts.Viewer))
            sections.AddRange(Dashboard(facts));

        sections.Add(Profile(facts));
        sections.RemoveAll(section => section.Entries.Count == 0);

        // Only Rune pages: plugin entries open through the plugin routes every app already has.
        List<string> routes = [.. pageRoutes.Distinct().Order(StringComparer.Ordinal)];
        IReadOnlyList<string> components = KitScreens.FrameOf(screen);

        return new(sections, routes, components, UpdateOn, VersionOf(sections, routes, components));
    }

    /// <summary>The entries of the library section: the tabs above a library page of a phone.</summary>
    public static IReadOnlyList<FrameEntry> LibraryEntries(FrameFacts facts) =>
        Library(facts).Entries;

    /// <summary>The app route of a page: "pages/libraries/{libraryId}" -> "/libraries/{libraryId}". The app asks "/pages" + its path.</summary>
    public static string AppRouteOf(string pageRoute)
    {
        string route = pageRoute.Trim('/');
        if (route.StartsWith(PagePrefix, StringComparison.Ordinal))
            route = route[PagePrefix.Length..];

        return "/" + route;
    }

    private const string PagePrefix = "pages/";

    private static bool MayManage(FrameViewer viewer) =>
        viewer is FrameViewer.Owner or FrameViewer.Manager;

    private static bool HasMusic(FrameFacts facts) =>
        facts.Libraries.Any(library => library.Type == "music");

    private static bool HasVideo(FrameFacts facts) =>
        facts.Libraries.Any(library => library.Type != "music");

    private static FrameSection Main(FrameFacts facts)
    {
        List<FrameEntry> entries =
        [
            Entry("home", "nav.home", "home1", "/home"),
            Entry("search", "nav.search", "searchMagnifyingGlass", "/search"),
            Entry("libraries", "nav.libraries", "folder", "/libraries"),
        ];

        if (HasMusic(facts))
            entries.Add(Entry("music", "nav.music", "noteDouble", "/music/start"));

        if (facts.HasPlayableDisc && (facts.OpticalAccess || MayManage(facts.Viewer)))
            entries.Add(Entry("physical-media", "nav.physical_media", "disk", "/physical-media"));

        return new("main", null, entries);
    }

    private static FrameSection Library(FrameFacts facts)
    {
        List<FrameEntry> entries =
        [
            .. facts
                .Libraries.Where(library => library.Type != "music")
                .OrderBy(library => library.Order)
                .Select(library => new FrameEntry(
                    library.Id,
                    Words.Verbatim(library.Title),
                    LibraryIcon(library.Type),
                    $"/libraries/{library.Id}"
                )),
        ];

        if (facts.Libraries.Any(library => library.Type == "movie"))
            entries.Add(
                Entry("collections", "library.base.collections", "collection1", "/collection")
            );

        if (HasVideo(facts))
        {
            entries.Add(Entry("specials", "library.base.specials", "sparkles", "/specials"));
            entries.Add(Entry("genres", "library.base.genres", "witchHat", "/genres"));
            entries.Add(Entry("favorites", "library.base.favorites", "heart", "/favorites"));
            entries.Add(Entry("lists", "library.base.my_lists", "bulletList", "/lists"));
        }

        if (HasVideo(facts) && facts.HasAnime)
        {
            entries.Add(
                Entry("anime-themes", "library.base.anime_themes", "witchHat", "/anime/themes")
            );
            entries.Add(
                Entry(
                    "anime-demographics",
                    "library.base.anime_demographics",
                    "user",
                    "/anime/demographics"
                )
            );
            entries.Add(
                Entry(
                    "anime-seasons",
                    "library.base.anime_seasons",
                    "collection1",
                    "/anime/seasons"
                )
            );
        }

        entries.AddRange(PluginsIn(facts, "library"));
        entries.AddRange(PluginsIn(facts, "video"));
        return new("library", "nav.libraries", entries);
    }

    private static FrameSection Music(FrameFacts facts) =>
        new(
            "music",
            "nav.music",
            [
                Entry("music-start", "nav.start", "folder", "/music/start"),
                Entry("music-artists", "nav.artists", "speaker", "/music/artists"),
                Entry("music-albums", "nav.albums", "disk", "/music/albums"),
                Entry("music-genres", "library.base.genres", "noteClefTreble", "/music/genres"),
                Entry("music-tracks", "nav.songs_you_like", "heart", "/music/tracks"),
                .. PluginsIn(facts, "music"),
            ]
        );

    private static FrameSection Preferences() =>
        new(
            "preferences",
            "nav.preferences",
            [
                Entry("preferences-display", "nav.display", "tv", "/preferences/display"),
                Entry(
                    "preferences-playback",
                    "preferences.display.section_playback",
                    "playCircle",
                    "/preferences/playback"
                ),
                Entry("preferences-devices", "nav.devices", "devices", "/preferences/devices"),
                Entry(
                    "preferences-notifications",
                    "nav.notification_preferences",
                    "bellNotification",
                    "/preferences/notifications"
                ),
            ]
        );

    private static IEnumerable<FrameSection> Dashboard(FrameFacts facts)
    {
        yield return new(
            "dashboard-system",
            "nav.system",
            [
                Entry("system", "nav.system_info", "gridMasonry", "/dashboard/system"),
                Entry("configuration", "nav.configuration", "settings", "/dashboard/configuration"),
                Entry("users", "nav.users", "users", "/dashboard/users"),
                Entry("dashboard-libraries", "nav.libraries", "folder", "/dashboard/libraries"),
                Entry("storage", "nav.storage", "serversRack", "/dashboard/storage"),
                Entry("storage-usage", "nav.storage_usage", "pieChart", "/dashboard/storage/usage"),
            ]
        );

        yield return new(
            "dashboard-content",
            "nav.content",
            [
                Entry(
                    "dashboard-specials",
                    "library.base.specials",
                    "sparkles",
                    "/dashboard/specials"
                ),
                Entry(
                    "recommendations",
                    "nav.recommendations",
                    "ticket",
                    "/dashboard/recommendations/movies"
                ),
                Entry("ripper", "nav.ripper", "disk", "/dashboard/ripper"),
                Entry(
                    "incomplete-encodes",
                    "nav.incomplete_encodes",
                    "alertCircle",
                    "/dashboard/incomplete-encodes"
                ),
            ]
        );

        yield return new(
            "dashboard-monitoring",
            "nav.monitoring",
            [
                Entry("activity", "nav.activity", "tag", "/dashboard/activity"),
                Entry("dashboard-devices", "nav.devices", "monitor", "/dashboard/devices"),
                Entry(
                    "live-sessions",
                    "nav.live_sessions",
                    "liveStream",
                    "/dashboard/live-sessions"
                ),
                Entry("logs", "nav.logs", "terminalBox", "/dashboard/logs"),
                Entry("notifications", "nav.notifications", "bell", "/dashboard/notifications"),
                Entry("inbox", "nav.inbox", "inbox", "/dashboard/inbox"),
            ]
        );

        List<FrameEntry> advanced =
        [
            Entry("intake", "nav.intake", "plugged", "/dashboard/intake"),
            Entry(
                "encoding-history",
                "nav.encoding_history",
                "clock",
                "/dashboard/encoding-history"
            ),
            Entry(
                "encoder-profiles",
                "nav.encoder_profiles",
                "playCircle",
                "/dashboard/encoderprofiles"
            ),
            Entry(
                "content-analysis",
                "nav.content_analysis",
                "scissors",
                "/dashboard/content-analysis"
            ),
        ];

        if (facts.DistributedEncoding)
            advanced.Add(
                Entry(
                    "distribution",
                    "dashboard.distribution.distribution",
                    "serversRack",
                    "/dashboard/distribution"
                )
            );

        advanced.Add(Entry("reclaim", "nav.reclaim", "disk", "/dashboard/reclaim"));
        advanced.Add(Entry("hardware", "nav.hardware", "speedometer", "/dashboard/hardware"));
        advanced.Add(Entry("plugins", "nav.plugins", "layers", "/dashboard/plugins"));
        advanced.Add(
            Entry("security-bans", "nav.security_bans", "shield", "/settings/security/bans")
        );
        advanced.AddRange(PluginsIn(facts, "dashboard"));
        yield return new("dashboard-advanced", "nav.advanced", advanced);
    }

    private static FrameSection Profile(FrameFacts facts)
    {
        List<FrameEntry> entries =
        [
            Entry("switch-server", "nav.switch_server", "serverSwitch", "/setup/select-servers"),
        ];

        if (MayManage(facts.Viewer))
            entries.Add(
                Entry("profile-dashboard", "nav.system", "gridMasonry", "/dashboard/system")
            );

        if (facts.Viewer != FrameViewer.Guest)
            entries.Add(
                Entry(
                    "profile-preferences",
                    "nav.preferences",
                    "paintSwatches",
                    "/preferences/display"
                )
            );

        entries.AddRange(PluginsIn(facts, "settings"));
        return new("profile", null, entries);
    }

    private static IEnumerable<FrameEntry> PluginsIn(FrameFacts facts, string section) =>
        facts
            .PluginEntries.Where(entry => entry.Section == section)
            .Select(entry => new FrameEntry(
                entry.Id,
                Words.Verbatim(entry.Label),
                entry.Icon,
                entry.Route
            ));

    private static FrameEntry Entry(string id, string key, string icon, string route) =>
        new(id, key, icon, route);

    private static string LibraryIcon(string type) =>
        type switch
        {
            "anime" => "star",
            "tv" => "monitor",
            "movie" => "movieClap",
            _ => "folder",
        };

    // A hash of the frame itself: the app keeps its stored frame while the version matches.
    private static string VersionOf(
        IReadOnlyList<FrameSection> sections,
        IReadOnlyList<string> routes,
        IReadOnlyList<string> components
    )
    {
        string shape = JsonSerializer.Serialize(
            new
            {
                sections,
                routes,
                components,
            }
        );
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(shape)))[..16];
    }
}
