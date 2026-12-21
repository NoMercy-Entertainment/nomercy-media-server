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

using System.Text.Json;
using FluentAssertions;
using NoMercy.PluginSdk.Abstractions;
using Xunit;

namespace NoMercy.Tests.Plugins;

public class PluginChannelTests
{
    private static PluginVersionEntry ReadVersion(string json) =>
        JsonSerializer.Deserialize<PluginVersionEntry>(json)!;

    private static PluginVersionEntry VersionOn(string version, string channel) =>
        ReadVersion(
            $$"""{"version":"{{version}}","downloadUrl":"https://example.test/a.zip","channel":"{{channel}}"}"""
        );

    private static PluginRepositoryEntry EntryWith(params PluginVersionEntry[] versions) =>
        new()
        {
            Id = Ulid.NewUlid(),
            Name = "Example",
            Description = "A made-up plugin",
            Versions = [.. versions],
        };

    [Fact]
    public void A_version_that_names_no_channel_reads_as_stable()
    {
        PluginVersionEntry version = ReadVersion(
            """{"version":"1.0.0","downloadUrl":"https://example.test/a.zip"}"""
        );

        version.Channel.Should().Be(PluginChannels.Stable);
    }

    [Fact]
    public void A_version_reads_the_channel_its_index_names()
    {
        VersionOn("1.1.0", "beta").Channel.Should().Be(PluginChannels.Beta);
    }

    [Theory]
    [InlineData("stable", true)]
    [InlineData("beta", true)]
    [InlineData("alpha", false)]
    [InlineData("Stable", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_stable_and_beta_are_installable_channels(string? channel, bool installable)
    {
        PluginChannels.IsInstallable(channel).Should().Be(installable);
    }

    [Fact]
    public void A_version_on_an_unknown_channel_is_never_the_newest_whatever_the_choice()
    {
        PluginRepositoryEntry entry = EntryWith(
            VersionOn("1.0.0", "stable"),
            VersionOn("3.0.0", "alpha")
        );

        PluginVersionRules.Newest(entry, PluginChannels.Beta)!.Version.Should().Be("1.0.0");
        PluginVersionRules.Newest(entry, PluginChannels.Stable)!.Version.Should().Be("1.0.0");
    }

    [Fact]
    public void A_beta_version_is_the_newest_only_for_an_owner_who_chose_beta()
    {
        PluginRepositoryEntry entry = EntryWith(
            VersionOn("1.0.0", "stable"),
            VersionOn("2.0.0", "beta")
        );

        PluginVersionRules.Newest(entry, PluginChannels.Beta)!.Version.Should().Be("2.0.0");
        PluginVersionRules.Newest(entry, PluginChannels.Stable)!.Version.Should().Be("1.0.0");
    }

    [Fact]
    public void An_unknown_channel_is_refused_with_its_code_and_names_the_channel()
    {
        PluginRefusal? refusal = PluginChannels.RefuseUnknown("alpha", "Example 3.0.0");

        refusal!.Code.Should().Be(PluginRefusalCodes.ChannelUnknown);
        refusal.Why.Should().Contain("'alpha'");
    }

    [Theory]
    [InlineData("stable")]
    [InlineData("beta")]
    public void A_known_channel_is_not_refused(string channel)
    {
        PluginChannels.RefuseUnknown(channel, "Example 1.0.0").Should().BeNull();
    }
}
