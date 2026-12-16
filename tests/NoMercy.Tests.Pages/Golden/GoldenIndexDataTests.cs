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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>Golden/index.json lists every golden file; every page route of the server has a golden.</summary>
[Trait("Category", "Unit")]
public sealed class GoldenIndexDataTests
{
    private const string IndexFile = "index.json";

    // The engine answers of the first three families are the spec of these pages.
    private static readonly (string File, string Route)[] EngineAnswers =
    [
        ("home/home.desktop.json", "pages/home"),
        ("home/home.tv.json", "pages/home"),
        ("home/home.no-libraries.json", "pages/home"),
        ("home/home.no-libraries.manager.json", "pages/home"),
        ("home/home.scanning.json", "pages/home"),
        ("home/home.music-only.json", "pages/home"),
        ("libraries/libraries.latest.json", "pages/libraries"),
        ("libraries/libraries.latest.tv.json", "pages/libraries"),
        ("library/library.movies.json", "pages/libraries/{libraryId}"),
        ("library/library.movies.tv.json", "pages/libraries/{libraryId}"),
        ("library/library.empty.json", "pages/libraries/{libraryId}"),
    ];

    private sealed record Entry(string Route, string File, string Screen);

    private static GoldenCase[] PageCases =>
        [
            .. DashboardDataTests.Cases,
            .. MediaDataTests.Cases,
            .. InfoDataTests.Cases,
            .. MusicDataTests.Cases,
        ];

    private static string ScreenOf(string file) =>
        file.Contains(".tv.") switch
        {
            true => nameof(Screen.Tv),
            false => nameof(Screen.Desktop),
        };

    private static List<Entry> Entries() =>
        [
            .. EngineAnswers.Select(answer => new Entry(
                answer.Route,
                answer.File,
                ScreenOf(answer.File)
            )),
            .. PageCases.Select(golden => new Entry(
                golden.Route,
                golden.File,
                golden.Screen.ToString()
            )),
            .. FrameDataTests.Cases.Select(frame => new Entry(
                "api/v1/frame",
                $"pages/frame/{frame.File}",
                nameof(Screen.Desktop)
            )),
        ];

    private static List<string> PageRoutes() =>
        [
            .. typeof(NoMercy.Pages.Frame.AppFrame)
                .Assembly.GetTypes()
                .Select(type => type.GetCustomAttribute<PageAttribute>())
                .OfType<PageAttribute>()
                .Select(page => page.Route)
                .Order(StringComparer.Ordinal),
        ];

    private static string Written(List<Entry> entries) =>
        JArray
            .FromObject(
                entries
                    .OrderBy(entry => entry.Route, StringComparer.Ordinal)
                    .ThenBy(entry => entry.File, StringComparer.Ordinal)
                    .Select(entry => new
                    {
                        route = entry.Route,
                        file = entry.File,
                        screen = entry.Screen,
                    })
            )
            .ToString(Formatting.Indented);

    [Fact]
    public async Task Index_ListsEveryGoldenFileWithItsRouteAndScreen()
    {
        string path = GoldenPages.GoldenPath(IndexFile);
        string written = Written(Entries());

        if (GoldenPages.Updating)
            await File.WriteAllTextAsync(path, written + "\n");

        (await File.ReadAllTextAsync(path)).TrimEnd('\n').Should().Be(written);
    }

    [Fact]
    public void Index_PointsOnlyAtFilesThatExist()
    {
        List<string> missing =
        [
            .. Entries()
                .Select(entry => entry.File)
                .Where(file => !File.Exists(GoldenPages.GoldenPath(file))),
        ];

        missing.Should().BeEmpty();
    }

    // libraries/{libraryId}: rendering whole throws in ApiLink.Fill (IndexOutOfRange), the add-folder action passes no id.
    // plugins/manage/{id} needs an installed plugin in the mocked IPluginManager; encoderprofiles/{id} needs a seeded profile and form sections.
    private static readonly string[] RoutesThatCannotRenderYet =
    [
        "pages/dashboard/libraries/{libraryId}",
        "pages/dashboard/plugins/manage/{id}",
        "pages/dashboard/encoderprofiles/{id}",
    ];

    [Fact]
    public void EveryPageRoute_HasAGolden()
    {
        HashSet<string> covered = [.. Entries().Select(entry => entry.Route)];

        PageRoutes()
            .Where(route => !covered.Contains(route))
            .Should()
            .BeEquivalentTo(RoutesThatCannotRenderYet);
    }

    [Fact]
    public void EveryGoldenFile_IsInTheIndex()
    {
        string root = GoldenPages.GoldenPath("");
        HashSet<string> listed = [.. Entries().Select(entry => entry.File)];
        List<string> unlisted =
        [
            .. Directory
                .GetFiles(root, "*.json", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
                .Where(file => !file.StartsWith("pending/") && file != IndexFile)
                .Where(file => !listed.Contains(file)),
        ];

        unlisted.Should().BeEmpty();
    }
}
