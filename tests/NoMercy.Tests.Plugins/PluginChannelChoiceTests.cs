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
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Provenance;
using Xunit;

namespace NoMercy.Tests.Plugins;

public class PluginChannelChoiceTests : IDisposable
{
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private readonly string _pluginsDir = Path.Combine(
        Path.GetTempPath(),
        $"nm-channel-choice-{Ulid.NewUlid():N}"
    );
    private readonly ConfigPluginInstallSourceStore _sources;

    public PluginChannelChoiceTests()
    {
        Directory.CreateDirectory(_pluginsDir);
        _sources = new(
            new PluginPlatformConfiguration(
                _pluginsDir,
                TestStorageHelper.CreateStorage(_pluginsDir)
            )
        );
    }

    public void Dispose()
    {
        if (Directory.Exists(_pluginsDir))
            Directory.Delete(_pluginsDir, recursive: true);
    }

    private static PluginRepositoryEntry EntryWith(
        params (string Version, string Channel)[] versions
    ) =>
        new()
        {
            Id = PluginId,
            Name = "Example",
            Description = "A made-up plugin",
            Versions =
            [
                .. versions.Select(version => new PluginVersionEntry
                {
                    Version = version.Version,
                    Channel = version.Channel,
                    DownloadUrl = "https://example.test/a.zip",
                }),
            ],
        };

    [Fact]
    public void A_plugin_follows_the_default_channel_until_the_owner_chooses()
    {
        _sources.ChannelOf(PluginId).Should().Be(PluginChannels.Default);
    }

    [Fact]
    public void The_choice_is_kept_beside_the_install_source_and_leaves_it_alone()
    {
        _sources.Record(
            PluginId,
            new() { Kind = PluginInstallSourceKind.Repository, Version = "1.0.0" }
        );

        _sources.SetChannel(PluginId, PluginChannels.Beta);

        _sources.ChannelOf(PluginId).Should().Be(PluginChannels.Beta);
        _sources.Find(PluginId)!.Version.Should().Be("1.0.0");
    }

    [Fact]
    public void A_new_install_record_keeps_the_choice()
    {
        _sources.SetChannel(PluginId, PluginChannels.Beta);

        _sources.Record(
            PluginId,
            new() { Kind = PluginInstallSourceKind.Repository, Version = "1.1.0" }
        );

        _sources.ChannelOf(PluginId).Should().Be(PluginChannels.Beta);
    }

    [Fact]
    public void Uninstalling_returns_the_plugin_to_the_default_channel()
    {
        _sources.SetChannel(PluginId, PluginChannels.Beta);

        _sources.Forget(PluginId);

        _sources.ChannelOf(PluginId).Should().Be(PluginChannels.Default);
    }

    [Theory]
    [InlineData(PluginChannels.Stable, PluginChannels.Beta, PluginChannels.Beta)]
    [InlineData(PluginChannels.Stable, PluginChannels.Stable, PluginChannels.Stable)]
    [InlineData(PluginChannels.Beta, PluginChannels.Stable, PluginChannels.Beta)]
    public void Installing_a_beta_version_by_hand_chooses_beta_and_a_stable_one_changes_nothing(
        string current,
        string installedVersionChannel,
        string expected
    )
    {
        PluginChannels.ChoiceAfterInstall(current, installedVersionChannel).Should().Be(expected);
    }

    [Fact]
    public void A_stable_owner_is_not_offered_an_update_to_a_newer_beta()
    {
        PluginRepositoryEntry entry = EntryWith(("1.0.0", "stable"), ("1.1.0-beta.1", "beta"));

        PluginVersionRules.UpdateFor(entry, "1.0.0", PluginChannels.Stable).Should().BeNull();
    }

    [Fact]
    public void A_beta_owner_is_offered_the_newer_beta()
    {
        PluginRepositoryEntry entry = EntryWith(("1.0.0", "stable"), ("1.1.0-beta.1", "beta"));

        PluginVersionRules
            .UpdateFor(entry, "1.0.0", PluginChannels.Beta)!
            .Version.Should()
            .Be("1.1.0-beta.1");
    }

    [Fact]
    public void A_stable_owner_on_a_beta_build_is_offered_the_release_that_follows_it()
    {
        PluginRepositoryEntry entry = EntryWith(("1.1.0-beta.2", "beta"), ("1.1.0", "stable"));

        PluginVersionRules
            .UpdateFor(entry, "1.1.0-beta.1", PluginChannels.Stable)!
            .Version.Should()
            .Be("1.1.0");
    }

    [Fact]
    public void A_stable_owner_on_a_beta_build_is_not_offered_an_older_release()
    {
        PluginRepositoryEntry entry = EntryWith(("1.0.0", "stable"), ("1.1.0-beta.1", "beta"));

        PluginVersionRules
            .UpdateFor(entry, "1.1.0-beta.1", PluginChannels.Stable)
            .Should()
            .BeNull();
    }
}
