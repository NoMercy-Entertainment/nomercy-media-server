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

using System.Xml.Linq;
using Xunit;

namespace NoMercy.Tests.Pages;

/// <summary>New code does not lean on legacy: no new project reaches the old services, repositories or hubs, not even through another project.</summary>
[Trait("Category", "Unit")]
public sealed class NoLegacyTests
{
    private static readonly string[] NewProjects =
    [
        "NoMercy.Pages",
        "NoMercy.Realtime",
        "NoMercy.Database",
        "NoMercy.Problems",
    ];
    private static readonly string[] Legacy = ["NoMercy.Api", "NoMercy.Data"];

    private static string Source()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);

        while (
            folder is not null && !File.Exists(Path.Combine(folder.FullName, "NoMercy.Server.sln"))
        )
            folder = folder.Parent;

        return Path.Combine(folder!.FullName, "src");
    }

    private static IEnumerable<string> ReferencesOf(string project)
    {
        string file = Path.Combine(Source(), project, $"{project}.csproj");

        // A reference outside src (the engine, the kit) is not legacy and is not walked.
        return XDocument
            .Load(file)
            .Descendants("ProjectReference")
            .Select(reference =>
                Path.GetFileNameWithoutExtension(
                    reference.Attribute("Include")!.Value.Replace('\\', '/')
                )
            )
            .Where(name => File.Exists(Path.Combine(Source(), name, $"{name}.csproj")));
    }

    private static List<string> ReachedFrom(string project)
    {
        HashSet<string> seen = [];
        Stack<string> open = new([project]);

        while (open.TryPop(out string? next))
            foreach (string reference in ReferencesOf(next))
                if (seen.Add(reference))
                    open.Push(reference);

        return seen.ToList();
    }

    public static TheoryData<string> Projects()
    {
        TheoryData<string> data = [];
        foreach (
            string project in NewProjects.Where(name =>
                Directory.Exists(Path.Combine(Source(), name))
            )
        )
            data.Add(project);
        return data;
    }

    [Fact]
    public void Every_guarded_project_exists_so_none_is_skipped()
    {
        NewProjects
            .Where(name => !File.Exists(Path.Combine(Source(), name, $"{name}.csproj")))
            .Should()
            .BeEmpty("a guarded name that is not a project silently guards nothing");
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void A_new_project_reaches_no_legacy_project(string project)
    {
        ReachedFrom(project)
            .Intersect(Legacy)
            .Should()
            .BeEmpty($"{project} is new code and may not use legacy");
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void A_new_project_answers_failures_with_the_catalogue_not_a_status_response(
        string project
    )
    {
        IEnumerable<string> sources = Directory
            .EnumerateFiles(Path.Combine(Source(), project), "*.cs", SearchOption.AllDirectories)
            .Where(file =>
                !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
            );

        sources
            .Where(file => File.ReadAllText(file).Contains("StatusResponseDto"))
            .Should()
            .BeEmpty($"{project} fails through ServerError and the problem catalogue");
    }
}
