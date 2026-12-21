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

using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.PluginSdk.Verification;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// Where the publisher keys come from: the keys this build shipped with, then
/// what nomercy.tv publishes, then what the owner configured. A server with no
/// network keeps the shipped keys and every part of it keeps working.
/// </summary>
public class PluginMarketplaceKeysTests
{
    private const string Active = "UbpdyF8xAjmWCWF0YWEOhfXO6OIUBcr39VsNw8jMiKQ=";

    private static readonly IReadOnlyDictionary<string, string> NoConfig =
        new Dictionary<string, string>();

    [Fact]
    public void The_shipped_keys_are_the_ones_nomercy_tv_publishes()
    {
        PluginMarketplaceKeys keys = Keys(NoConfig);

        keys.Any.Should().BeTrue();
        keys.Find("mk_2026_09c").Should().Be(Active);
        keys.Find("mk_2026_09b").Should().Be("XY/C4NlknNsxIjkhXMKtv3amk6kqlrGYe/kTc0uU/ro=");
        keys.Find("mk_2026_09").Should().Be("8llIlaK+E9+/rLiK246qcOWckL0m0Rs+F65SbPIaDu4=");
    }

    private const string OwnerKeyId = "owner_key";

    private static PluginMarketplaceKeys Keys(IReadOnlyDictionary<string, string> configured) =>
        new(configured, NullLogger<PluginMarketplaceKeys>.Instance);

    [Fact]
    public void Apply_RefusedKidTwice_IsLoggedOnceWithItsKid()
    {
        ListLogger logger = new();
        PluginMarketplaceKeys keys = new(NoConfig, new ListLoggerOf<PluginMarketplaceKeys>(logger));
        string body =
            $$"""{"keys":[{"kid":"mk_2026_10","alg":"Ed25519","public_key":"{{new TestSigningKey().PublicKey}}"}]}""";

        keys.Apply(body);
        keys.Apply(body);

        logger
            .Entries.Where(entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain("mk_2026_10");
    }

    [Fact]
    public void EndorsedContent_IsTheTagTheKidTheAlgorithmAndTheKeyOnePerLine()
    {
        PluginMarketplaceKeys
            .EndorsedContent("mk_2026_10", "QUJD")
            .Should()
            .Be("nomercy-marketplace-key-v1\nmk_2026_10\nEd25519\nQUJD");
    }

    private static Dictionary<string, string> Trusting(TestSigningKey owner) =>
        new() { [OwnerKeyId] = owner.PublicKey };

    /// <summary>The bytes a trusted key signs to vouch for a new kid; the SaaS signer writes the same.</summary>
    private static string Endorse(TestSigningKey endorser, string keyId, string publicKey) =>
        endorser.Sign($"nomercy-marketplace-key-v1\n{keyId}\nEd25519\n{publicKey}");

    private static string KeySet(
        string keyId,
        string publicKey,
        string endorsedBy,
        string endorsement
    ) =>
        $$"""{"keys":[{"kid":"{{keyId}}","alg":"Ed25519","public_key":"{{publicKey}}","active":true,"endorsed_by":"{{endorsedBy}}","endorsement":"{{endorsement}}","note":"new"}],"extra":1}""";

    [Fact]
    public void Apply_NewKidEndorsedByATrustedKey_IsAccepted()
    {
        TestSigningKey owner = new();
        string published = new TestSigningKey().PublicKey;
        PluginMarketplaceKeys keys = Keys(Trusting(owner));

        keys.Apply(
                KeySet("mk_2026_10", published, OwnerKeyId, Endorse(owner, "mk_2026_10", published))
            )
            .Should()
            .BeTrue();

        keys.Find("mk_2026_10").Should().Be(published);
        keys.Find("mk_2026_09c")
            .Should()
            .Be(Active, "a key set that omits a kid does not revoke it");
    }

    [Fact]
    public void Apply_PublishedValueForAShippedKid_IsIgnored()
    {
        TestSigningKey owner = new();
        string published = new TestSigningKey().PublicKey;
        PluginMarketplaceKeys keys = Keys(Trusting(owner));

        keys.Apply(
            KeySet("mk_2026_09c", published, OwnerKeyId, Endorse(owner, "mk_2026_09c", published))
        );

        keys.Find("mk_2026_09c")
            .Should()
            .Be(Active, "a shipped kid is pinned to its shipped value");
    }

    [Fact]
    public void Apply_UnendorsedNewKid_IsRefused()
    {
        PluginMarketplaceKeys keys = Keys(NoConfig);

        keys.Apply(
            $$"""{"keys":[{"kid":"mk_2026_10","alg":"Ed25519","public_key":"{{new TestSigningKey().PublicKey}}"}]}"""
        );

        keys.Find("mk_2026_10").Should().BeNull();
    }

    [Fact]
    public void Apply_NewKidEndorsedByAnUnknownKid_IsRefused()
    {
        TestSigningKey stranger = new();
        string published = new TestSigningKey().PublicKey;
        PluginMarketplaceKeys keys = Keys(NoConfig);

        keys.Apply(
            KeySet(
                "mk_2026_10",
                published,
                "mk_stranger",
                Endorse(stranger, "mk_2026_10", published)
            )
        );

        keys.Find("mk_2026_10").Should().BeNull();
    }

    [Fact]
    public void Apply_NewKidEndorsedByARevokedKid_IsRefused()
    {
        TestSigningKey owner = new();
        TestSigningKey middle = new();
        string published = new TestSigningKey().PublicKey;
        PluginMarketplaceKeys keys = Keys(Trusting(owner));
        keys.Apply(
            KeySet(
                "mk_middle",
                middle.PublicKey,
                OwnerKeyId,
                Endorse(owner, "mk_middle", middle.PublicKey)
            )
        );
        keys.Apply("""{"keys":[{"kid":"mk_middle","revoked":true}]}""");

        keys.Apply(
            KeySet("mk_2026_10", published, "mk_middle", Endorse(middle, "mk_2026_10", published))
        );

        keys.Find("mk_middle").Should().BeNull();
        keys.Find("mk_2026_10").Should().BeNull();
    }

    [Fact]
    public void Apply_EndorsementOverAnotherPublicKey_IsRefused()
    {
        TestSigningKey owner = new();
        string published = new TestSigningKey().PublicKey;
        string endorsed = new TestSigningKey().PublicKey;
        PluginMarketplaceKeys keys = Keys(Trusting(owner));

        keys.Apply(
            KeySet("mk_2026_10", published, OwnerKeyId, Endorse(owner, "mk_2026_10", endorsed))
        );

        keys.Find("mk_2026_10").Should().BeNull();
    }

    [Fact]
    public void A_key_marked_revoked_is_dropped_even_when_it_shipped_with_the_build()
    {
        PluginMarketplaceKeys keys = Keys(NoConfig);

        keys.Apply(
            """{"keys":[{"kid":"mk_2026_09","alg":"Ed25519","public_key":"8llIlaK+E9+/rLiK246qcOWckL0m0Rs+F65SbPIaDu4=","active":false,"revoked":true}]}"""
        );

        keys.Find("mk_2026_09").Should().BeNull();
        keys.Find("mk_2026_09c").Should().Be(Active);
    }

    [Fact]
    public void The_owners_configured_keys_are_merged_on_top()
    {
        PluginMarketplaceKeys keys = Keys(
            new Dictionary<string, string> { ["own"] = "T1dO", ["mk_2026_09c"] = "T1ZFUg==" }
        );

        keys.Find("own").Should().Be("T1dO");
        keys.Find("mk_2026_09c").Should().Be("T1ZFUg==");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"keys":"nope"}""")]
    [InlineData("""{"other":[]}""")]
    public void An_answer_that_is_not_a_key_set_changes_nothing(string body)
    {
        PluginMarketplaceKeys keys = Keys(NoConfig);

        keys.Apply(body).Should().BeFalse();
        keys.Find("mk_2026_09c").Should().Be(Active);
    }

    [Fact]
    public async Task A_fetch_that_fails_keeps_the_keys_and_logs_once()
    {
        PluginMarketplaceKeys keys = Keys(NoConfig);
        ListLogger logger = new();
        PluginMarketplaceKeyClient client = new(
            new HttpClient(new StatusHandler(HttpStatusCode.BadGateway)),
            keys,
            new ListLoggerOf<PluginMarketplaceKeyClient>(logger)
        );

        await client.RefreshAsync(new("https://api.nomercy.tv/v1/marketplace/keys.json"));
        await client.RefreshAsync(new("https://api.nomercy.tv/v1/marketplace/keys.json"));

        keys.Find("mk_2026_09c").Should().Be(Active);
        logger
            .Entries.Where(entry => entry.Level >= Microsoft.Extensions.Logging.LogLevel.Warning)
            .Should()
            .HaveCount(1);
    }

    [Fact]
    public async Task A_fetch_that_answers_adds_the_published_keys()
    {
        TestSigningKey owner = new();
        string published = new TestSigningKey().PublicKey;
        PluginMarketplaceKeys keys = Keys(Trusting(owner));
        PluginMarketplaceKeyClient client = new(
            new HttpClient(
                new BodyHandler(
                    KeySet(
                        "mk_2026_10",
                        published,
                        OwnerKeyId,
                        Endorse(owner, "mk_2026_10", published)
                    )
                )
            ),
            keys,
            NullLogger<PluginMarketplaceKeyClient>.Instance
        );

        await client.RefreshAsync(new("https://api.nomercy.tv/v1/marketplace/keys.json"));

        keys.Find("mk_2026_10").Should().Be(published);
    }

    private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(status));
    }

    private sealed class BodyHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
            );
    }
}
