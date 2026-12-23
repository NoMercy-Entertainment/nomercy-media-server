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
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Verification;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>A plugin that is already installed stops when the key that signed it is revoked.</summary>
public sealed class PluginSigningKeyRunCheckTests : IDisposable
{
    private const string SignedWith = "mk_2026_09c";
    private const string Revocation = $$"""{"keys":[{"kid":"{{SignedWith}}","revoked":true}]}""";
    private static readonly Ulid SampleId = Ulid.Parse("01JS1GNEDSAMP0E00000000000");

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        $"nm-signing-key-{Ulid.NewUlid():N}"
    );
    private readonly ConfigPluginInstallSourceStore _sources;

    public PluginSigningKeyRunCheckTests()
    {
        Directory.CreateDirectory(_folder);
        _sources = new(
            new PluginPlatformConfiguration(_folder, TestStorageHelper.CreateStorage(_folder))
        );
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public void A_revoked_key_stops_the_plugin_it_signed()
    {
        PluginMarketplaceKeys keys = Keys([]);
        InstalledWith(SignedWith);
        Check(keys).Should().BeNull("nothing is revoked yet");

        keys.Apply(Revocation);

        PluginRefusal refusal = Check(keys)!;
        refusal.Code.Should().Be(PluginRefusalCodes.Revoked);
        refusal.Why.Should().Contain(SignedWith);
        refusal.Fix.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_revoked_key_leaves_a_plugin_another_key_signed_running()
    {
        PluginMarketplaceKeys keys = Keys([]);
        InstalledWith("mk_2026_09b");

        keys.Apply(Revocation);

        Check(keys).Should().BeNull();
    }

    [Fact]
    public void A_key_this_server_does_not_know_stops_nothing()
    {
        InstalledWith("mk_heard_of_before_this_start");

        Check(Keys([])).Should().BeNull("a start without internet knows only the shipped keys");
    }

    [Fact]
    public void A_plugin_without_a_recorded_key_keeps_running()
    {
        PluginMarketplaceKeys keys = Keys([]);
        InstalledWith(keyId: null);

        keys.Apply(Revocation);

        Check(keys).Should().BeNull();
    }

    [Fact]
    public void A_key_the_owner_configured_is_never_revoked_from_outside()
    {
        PluginMarketplaceKeys keys = Keys(new() { [SignedWith] = new TestSigningKey().PublicKey });
        InstalledWith(SignedWith);

        keys.Apply(Revocation);

        Check(keys).Should().BeNull();
    }

    private void InstalledWith(string? keyId) =>
        _sources.Record(
            SampleId,
            new() { Kind = PluginInstallSourceKind.Repository, KeyId = keyId }
        );

    private PluginRefusal? Check(IPluginTrustedKeys keys) =>
        new PluginSigningKeyRunCheck(_sources, keys).Check(
            new()
            {
                Id = SampleId,
                Name = "Sample",
                Description = "A sample plugin.",
                Version = new(1, 0, 0),
                Status = PluginStatus.Active,
                AssemblyPath = Path.Combine(_folder, "Sample.dll"),
            }
        );

    private static PluginMarketplaceKeys Keys(Dictionary<string, string> configured) =>
        new(configured, NullLogger<PluginMarketplaceKeys>.Instance);
}
