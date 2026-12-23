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

using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Routing;
using Newtonsoft.Json.Linq;
using NoMercy.Authorization;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>
/// The engine answers of a family are the spec of the real page. Each real page is rendered whole
/// and its shape compared with the engine answer; the known gaps are listed in the family's mismatches.txt.
/// Set NOMERCY_UPDATE_GOLDEN=1 to write mismatches.txt again (never the engine answers).
/// </summary>
[Trait("Category", "Unit")]
public sealed class RunePageGoldenTests
{
    private const string FilmsId = "01JZ0000000000000000000001";

    private static string GoldenPath(
        string family,
        string name,
        [CallerFilePath] string source = ""
    ) => Path.Combine(Path.GetDirectoryName(source)!, family, name);

    private sealed record Case(
        string File,
        Func<PageController> Page,
        string Path,
        string? LibraryId
    );

    private static readonly Dictionary<string, Case[]> Families = new()
    {
        ["home"] =
        [
            new(
                "home.desktop.json",
                () =>
                    HomePageSlotTests.PageFor(
                        Screen.Desktop,
                        rights: MediaPermissionKeys.HistoryWrite
                    ),
                "/api/v1/home",
                null
            ),
            new("home.tv.json", () => HomePageSlotTests.PageFor(Screen.Tv), "/api/v1/home", null),
            new(
                "home.no-libraries.json",
                () => HomePageSlotTests.PageFor(Screen.Desktop, PageDatabases.NoLibraries),
                "/api/v1/home",
                null
            ),
            new(
                "home.no-libraries.manager.json",
                () =>
                    HomePageSlotTests.PageFor(
                        Screen.Desktop,
                        PageDatabases.NoLibraries,
                        manager: true
                    ),
                "/api/v1/home",
                null
            ),
            new(
                "home.scanning.json",
                () => HomePageSlotTests.PageFor(Screen.Desktop, PageDatabases.Scanning),
                "/api/v1/home",
                null
            ),
            new(
                "home.music-only.json",
                () => HomePageSlotTests.PageFor(Screen.Desktop, PageDatabases.MusicOnly),
                "/api/v1/home",
                null
            ),
        ],
        ["libraries"] =
        [
            new(
                "libraries.latest.json",
                () => LibrariesPageAnimeTests.PageWithNoAnime(Screen.Desktop, "en"),
                "/api/v1/libraries",
                null
            ),
            new(
                "libraries.latest.tv.json",
                () => LibrariesPageAnimeTests.PageWithNoAnime(Screen.Tv, "en"),
                "/api/v1/libraries",
                null
            ),
        ],
        ["library"] =
        [
            new(
                "library.movies.json",
                () => LibrariesPageSlotTests.OneLibraryIn(Screen.Desktop, "en"),
                $"/api/v1/libraries/{FilmsId}",
                FilmsId
            ),
            new(
                "library.movies.tv.json",
                () => LibrariesPageSlotTests.OneLibraryIn(Screen.Tv, "en"),
                $"/api/v1/libraries/{FilmsId}",
                FilmsId
            ),
            new(
                "library.empty.json",
                () => LibrariesPageSlotTests.EmptyLibraryIn(Screen.Desktop),
                $"/api/v1/libraries/{FilmsId}",
                FilmsId
            ),
        ],
    };

    public static TheoryData<string> FamilyNames() => [.. Families.Keys];

    [Theory]
    [MemberData(nameof(FamilyNames))]
    public async Task The_real_page_has_the_shape_of_the_engine_answer(string family)
    {
        List<string> found = [];

        foreach (Case golden in Families[family])
        {
            JObject engine = JObject.Parse(
                await File.ReadAllTextAsync(GoldenPath(family, golden.File))
            );
            JObject page = await Render(golden);
            found.AddRange(AnswerShape.Differences(golden.File, engine, page));
        }

        string known = GoldenPath(family, "mismatches.txt");
        if (Environment.GetEnvironmentVariable("NOMERCY_UPDATE_GOLDEN") == "1")
            await File.WriteAllLinesAsync(known, found);

        string[] listed = await File.ReadAllLinesAsync(known);
        found
            .Should()
            .Equal(
                listed,
                $"every gap between the real {family} page and the engine answer is listed in {known}"
            );
    }

    private static async Task<JObject> Render(Case golden)
    {
        PageController page = golden.Page();
        page.HttpContext.Request.Path = golden.Path;

        Dictionary<string, object?> arguments = [];
        page.ControllerContext.RouteData = new(new RouteValueDictionary());
        if (golden.LibraryId is { } libraryId)
        {
            page.ControllerContext.RouteData.Values["libraryId"] = libraryId;
            arguments["libraryId"] = Ulid.Parse(libraryId);
            arguments["after"] = null;
        }

        PageRenderer renderer = (PageRenderer)
            page.HttpContext.RequestServices.GetService(typeof(PageRenderer))!;
        PageAnswer answer = await renderer.WholePage(page, arguments);

        return JObject.Parse(RuneJson.Write(answer));
    }
}
