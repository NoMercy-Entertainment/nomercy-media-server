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
using NoMercy.PluginSdk.Abstractions;
using Xunit;

namespace NoMercy.Tests.Plugins;

public class PluginVersionOrderTests
{
    private static PluginRepositoryEntry EntryWith(params string[] versions) =>
        new()
        {
            Id = Ulid.NewUlid(),
            Name = "Example",
            Description = "A made-up plugin",
            Versions =
            [
                .. versions.Select(version => new PluginVersionEntry
                {
                    Version = version,
                    DownloadUrl = "https://example.test/a.zip",
                    Channel = PluginChannels.Stable,
                }),
            ],
        };

    [Theory]
    [InlineData("1.1.0-beta.1", "1.1.0", -1)]
    [InlineData("1.1.0", "1.1.0-beta.1", 1)]
    [InlineData("1.1.0-beta.2", "1.1.0-beta.10", -1)]
    [InlineData("1.1.0-beta", "1.1.0-beta.1", -1)]
    [InlineData("1.1.0-alpha", "1.1.0-beta", -1)]
    [InlineData("1.1.0-1", "1.1.0-alpha", -1)]
    [InlineData("1.1.0-beta.1", "1.0.9", 1)]
    [InlineData("1.2.0", "1.10.0", -1)]
    [InlineData("1.1.0+build5", "1.1.0", 0)]
    [InlineData("not-a-version", "0.0.1", -1)]
    public void Compare_follows_semver_precedence_with_prerelease(
        string left,
        string right,
        int expected
    )
    {
        Math.Sign(PluginVersionRules.Compare(left, right)).Should().Be(expected);
    }

    [Fact]
    public void The_release_is_newer_than_its_own_prerelease_and_not_the_other_way()
    {
        PluginVersionRules.IsNewer("1.1.0", "1.1.0-beta.1").Should().BeTrue();
        PluginVersionRules.IsNewer("1.1.0-beta.1", "1.1.0").Should().BeFalse();
    }

    [Fact]
    public void A_later_prerelease_is_newer_than_an_earlier_one()
    {
        PluginVersionRules.IsNewer("1.1.0-beta.2", "1.1.0-beta.1").Should().BeTrue();
    }

    [Fact]
    public void Newest_prefers_the_release_over_its_own_prerelease()
    {
        PluginRepositoryEntry entry = EntryWith("1.1.0-beta.1", "1.1.0", "1.0.0");

        PluginVersionRules.Newest(entry, PluginChannels.Stable)!.Version.Should().Be("1.1.0");
    }
}
