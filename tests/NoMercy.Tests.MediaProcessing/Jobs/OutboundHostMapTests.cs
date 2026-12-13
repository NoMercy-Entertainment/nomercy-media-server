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
using NoMercy.Tests.Common;

namespace NoMercy.Tests.MediaProcessing.Jobs;

[Trait("Category", "Unit")]
public class OutboundHostMapTests
{
    private static readonly Regex HostInSource = new(
        @"https?://(?<host>[a-z0-9-]+(?:\.[a-z0-9-]+)*\.[a-z]{2,})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled,
        TimeSpan.FromSeconds(5)
    );

    private static readonly Regex HostInDoc = new(
        @"`(?<host>[a-z0-9-]+(?:\.[a-z0-9-]+)*\.[a-z]{2,})`",
        RegexOptions.IgnoreCase | RegexOptions.Compiled,
        TimeSpan.FromSeconds(5)
    );

    internal static SortedSet<string> HostsFound(IEnumerable<string> sources)
    {
        SortedSet<string> hosts = [];
        foreach (string source in sources)
            foreach (Match match in HostInSource.Matches(source))
                hosts.Add(match.Groups["host"].Value.ToLowerInvariant());
        return hosts;
    }

    internal static SortedSet<string> HostsMissingFrom(string doc, IEnumerable<string> hosts)
    {
        HashSet<string> documented = HostInDoc
            .Matches(doc)
            .Select(m => m.Groups["host"].Value.ToLowerInvariant())
            .ToHashSet();
        return new SortedSet<string>(hosts.Where(h => !documented.Contains(h)));
    }

    [Fact]
    public void HostsMissingFrom_AHostTheDocLacks_IsReported()
    {
        SortedSet<string> found = HostsFound(["Url = \"https://tracker.example.org/v1\";"]);

        HostsMissingFrom("| `api.nomercy.tv` | register |", found)
            .Should()
            .BeEquivalentTo(["tracker.example.org"]);
    }

    [Fact]
    public void HostsFound_ReadsEveryUrlForm()
    {
        SortedSet<string> found = HostsFound(
            [
                "\"https://one.example.org/a\"",
                "$\"http://two.example.org/{id}\"",
                "@\"https://three.example.org\"",
            ]
        );

        found.Should().BeEquivalentTo(["one.example.org", "two.example.org", "three.example.org"]);
    }

    [Fact]
    public void Source_EveryHostInAUrlLiteral_IsInTheOutboundCallMap()
    {
        string doc = File.ReadAllText(RepoPaths.At("docs", "outbound-calls.md"));
        IEnumerable<string> sources = RepoPaths.SourceFiles().Select(File.ReadAllText);

        HostsMissingFrom(doc, HostsFound(sources))
            .Should()
            .BeEmpty("docs/outbound-calls.md lists every host the server names in a URL");
    }
}
