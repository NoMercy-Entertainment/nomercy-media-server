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
using System.Text.RegularExpressions;
using NoMercy.Rune;

namespace NoMercy.Pages.Frame;

/// <summary>Builds the frame for one user from the facts. Pure: the same facts give the same frame.</summary>
public static partial class AppFrame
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
        List<FrameSection> sections =
        [
            Main(facts, screen),
            Library(facts),
        ];

        if (HasMusic(facts))
            sections.Add(Music(facts));

        if (facts.Viewer != FrameViewer.Guest)
            sections.Add(Preferences());

        if (MayManage(facts.Viewer))
            sections.AddRange(Dashboard(facts));

        sections.Add(Profile(facts));
        sections.RemoveAll(section => section.Entries.Count == 0);

        // Only Rune pages: plugin entries open through the plugin routes every app already has.
        // A page is listed once it matches today's screen; the dashboard pages do not yet.
        List<string> routes =
        [
            .. pageRoutes
                .Where(route => !IsDashboard(route))
                .Distinct()
                .Order(StringComparer.Ordinal),
        ];
        IReadOnlyList<string> components = KitScreens.FrameOf(screen);

        return new(sections, routes, components, UpdateOn, VersionOf(sections, routes, components));
    }

    private static bool IsDashboard(string route) => route.Split('/') is [_, "dashboard", ..];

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

    /// <summary>The app routes of a page: "pages/{kind:regex(^(movie|tv)$)}/{id}" -> "/movie/{id}" and "/tv/{id}".</summary>
    public static IReadOnlyList<string> AppRoutesOf(string pageRoute) =>
        [
            .. AppRouteOf(pageRoute)[1..]
                .Split('/')
                .Aggregate<string, IEnumerable<string>>([string.Empty], (routes, part) =>
                    routes.SelectMany(route =>
                        ChoicesOf(part).Select(choice => route + "/" + choice)
                    )
                ),
        ];

    // "{kind:regex(^(movie|tv)$)}" -> "movie" and "tv"; any other part stays as it is.
    private static IEnumerable<string> ChoicesOf(string part)
    {
        Match choices = RouteChoices().Match(part);

        if (!choices.Success)
            return [part];

        return choices.Groups["choices"].Value.Split('|');
    }

    [GeneratedRegex(
        @"^\{\w+:regex\(\^\((?<choices>[^()]+)\)\$\)\}$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 100
    )]
    private static partial Regex RouteChoices();

    private const string PagePrefix = "pages/";

    private static bool MayManage(FrameViewer viewer) =>
        viewer is FrameViewer.Owner or FrameViewer.Manager;

    private const string MusicType = "music";

    private static bool IsVideo(FrameLibrary library) => library.Type != MusicType;

    private static bool HasMusic(FrameFacts facts) => !facts.Libraries.All(IsVideo);

    private static bool HasVideo(FrameFacts facts) => facts.Libraries.Any(IsVideo);

    // The icon each menu shows today: the desktop navbar the double note, every other menu the note pair.
    private static string MusicIcon(Screen screen) =>
        screen switch
        {
            Screen.Desktop => "noteDouble",
            _ => "noteEighthPair",
        };

    private static FrameSection Main(FrameFacts facts, Screen screen)
    {
        List<FrameEntry> entries =
        [
            Entry("home", "nav.home", "home1", "/home"),
            Entry("search", "nav.search", "searchMagnifyingGlass", "/search"),
            Entry("libraries", "nav.libraries", "folder", "/libraries"),
        ];

        if (HasMusic(facts))
            entries.Add(Entry("music", "nav.music", MusicIcon(screen), "/music/start"));

        if (facts.HasPlayableDisc && (facts.OpticalAccess || MayManage(facts.Viewer)))
            entries.Add(Entry("physical-media", "nav.physical_media", "disk", "/physical-media"));

        return new("main", null, entries);
    }

    private static FrameSection Library(FrameFacts facts)
    {
        List<FrameEntry> entries = [.. VideoLibraries(facts)];

        if (facts.Libraries.Any(library => library.Type == "movie"))
            entries.Add(
                Entry("collections", "library.base.collections", "collection1", "/collection")
            );

        if (HasVideo(facts))
            entries.AddRange(VideoLists());

        if (HasVideo(facts) && facts.HasAnime)
            entries.AddRange(AnimeLists());

        entries.AddRange(PluginsIn(facts, "library"));
        entries.AddRange(PluginsIn(facts, "video"));
        return new("library", "nav.libraries", entries);
    }

    private static IEnumerable<FrameEntry> VideoLibraries(FrameFacts facts) =>
        facts
            .Libraries.Where(IsVideo)
            .OrderBy(library => library.Order)
            .Select(library => new FrameEntry(
                library.Id,
                Words.Verbatim(library.Title),
                LibraryIcon(library.Type),
                $"/libraries/{library.Id}"
            ));

    private static FrameEntry[] VideoLists() =>
        [
            Entry("specials", "library.base.specials", "sparkles", "/specials"),
            Entry("genres", "library.base.genres", "witchHat", "/genres"),
            Entry("favorites", "library.base.favorites", "heart", "/favorites"),
            Entry("lists", "library.base.my_lists", "bulletList", "/lists"),
        ];

    private static FrameEntry[] AnimeLists() =>
        [
            Entry("anime-themes", "library.base.anime_themes", "witchHat", "/anime/themes"),
            Entry(
                "anime-demographics",
                "library.base.anime_demographics",
                "user",
                "/anime/demographics"
            ),
            Entry("anime-seasons", "library.base.anime_seasons", "collection1", "/anime/seasons"),
        ];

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

    private static FrameSection[] Dashboard(FrameFacts facts) =>
        [
            DashboardSystem(),
            DashboardContent(facts),
            DashboardMonitoring(),
            DashboardAdvanced(facts),
        ];

    private static FrameSection DashboardSystem() =>
        new(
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

    private static FrameSection DashboardContent(FrameFacts facts) =>
        new(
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
                .. Ripper(facts),
                Entry(
                    "incomplete-encodes",
                    "nav.incomplete_encodes",
                    "alertCircle",
                    "/dashboard/incomplete-encodes"
                ),
            ]
        );

    private static FrameSection DashboardMonitoring() =>
        new(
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

    private static FrameSection DashboardAdvanced(FrameFacts facts) =>
        new(
            "dashboard-advanced",
            "nav.advanced",
            [
                .. EncodingEntries(),
                .. Distribution(facts),
                Entry("reclaim", "nav.reclaim", "disk", "/dashboard/reclaim"),
                Entry("hardware", "nav.hardware", "speedometer", "/dashboard/hardware"),
                Entry("plugins", "nav.plugins", "layers", "/dashboard/plugins"),
                Entry("security-bans", "nav.security_bans", "shield", "/dashboard/security"),
                .. PluginsIn(facts, "dashboard"),
            ]
        );

    private static FrameEntry[] EncodingEntries() =>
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

    private static FrameEntry[] Ripper(FrameFacts facts) =>
        facts.HasDiscDrive switch
        {
            true => [Entry("ripper", "nav.ripper", "disk", "/dashboard/ripper")],
            false => [],
        };

    private static FrameEntry[] Distribution(FrameFacts facts) =>
        facts.DistributedEncoding switch
        {
            true =>
            [
                Entry(
                    "distribution",
                    "dashboard.distribution.distribution",
                    "serversRack",
                    "/dashboard/distribution"
                ),
            ],
            false => [],
        };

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
            entries.AddRange([
                Entry(
                    "profile-preferences",
                    "nav.preferences",
                    "paintSwatches",
                    "/preferences/display"
                ),
                Entry("profile-activity", "nav.activity", "tag", "/activity"),
            ]);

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

    private static FrameEntry Entry(string id, Text key, string icon, string route) =>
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
