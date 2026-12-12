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

using System.Text.RegularExpressions;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed partial class NoLevelChecksTests
{
    private static readonly string[] PluginFilesThatAreNotRoleChecks =
    [
        Path.Combine("src", "NoMercy.Plugins", "PluginLoadContext.cs"),
        Path.Combine("src", "NoMercy.Plugins", "Network", "PluginNetworkAllowlistHandler.cs"),
        Path.Combine("src", "NoMercy.Plugins", "Access", "IPluginAccessResolver.cs"),
        Path.Combine("src", "NoMercy.Plugins", "Access", "PluginAccessResolver.cs"),
        // Fills the owner flag of the plugin identity (plugin SDK contract);
        // it is not a server access check.
        Path.Combine("src", "NoMercy.Api", "Plugins", "PluginCallers.cs"),
    ];

    [GeneratedRegex(
        @"\b(IsOwner|IsModerator|IsAllowed|IsOpticalAccess)\(",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex LevelCall();

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (
            directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "NoMercy.Server.sln"))
        )
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new InvalidOperationException("NoMercy.Server.sln not found");
    }

    private static List<string> LevelCallSites(string root, IEnumerable<string> excludedFiles)
    {
        HashSet<string> excluded = excludedFiles.ToHashSet(StringComparer.Ordinal);
        List<string> sites = [];
        foreach (
            string file in Directory.EnumerateFiles(
                Path.Combine(root, "src"),
                "*.cs",
                SearchOption.AllDirectories
            )
        )
        {
            string relative = Path.GetRelativePath(root, file);
            if (excluded.Contains(relative))
                continue;

            sites.AddRange(
                File.ReadLines(file)
                    .Select((line, index) => (line, number: index + 1))
                    .Where(entry => LevelCall().IsMatch(entry.line))
                    .Select(entry => $"{relative}:{entry.number}")
            );
        }

        return sites;
    }

    [Fact]
    public void Src_AsksForNoLevel_OnlyForOneNamedRight()
    {
        List<string> sites = LevelCallSites(RepoRoot(), PluginFilesThatAreNotRoleChecks);

        sites
            .Should()
            .BeEmpty("code asks for one named right; only MediaRoleResolver knows levels");
    }

    [Fact]
    public void ExceptionList_NamesOnlyFilesThatStillHoldALevelCall()
    {
        string root = RepoRoot();

        List<string> stale =
        [
            .. PluginFilesThatAreNotRoleChecks.Where(file =>
                !File.ReadLines(Path.Combine(root, file)).Any(line => LevelCall().IsMatch(line))
            ),
        ];

        stale.Should().BeEmpty("a file without a level call needs no entry on the list");
    }

    [Fact]
    public void LevelCallSites_ListsAPlantedCall_WithItsFileAndLine()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string source = Path.Combine(root, "src");
        Directory.CreateDirectory(source);
        File.WriteAllText(
            Path.Combine(source, "Planted.cs"),
            "class A\n{\n    bool B() => policy.IsModerator(User);\n}\n"
        );
        try
        {
            List<string> sites = LevelCallSites(root, []);

            sites.Should().Equal(Path.Combine("src", "Planted.cs") + ":3");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LevelCallSites_SkipsAFileOnTheClosedExceptionList()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string source = Path.Combine(root, "src");
        Directory.CreateDirectory(source);
        File.WriteAllText(
            Path.Combine(source, "Allowed.cs"),
            "class A { bool B() => IsOwner(id); }\n"
        );
        try
        {
            List<string> sites = LevelCallSites(root, [Path.Combine("src", "Allowed.cs")]);

            sites.Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
