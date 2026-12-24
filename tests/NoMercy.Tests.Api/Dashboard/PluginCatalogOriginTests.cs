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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Dependencies;
using NoMercy.PluginSdk.Verification;
using NoMercy.Storage;
using NoMercy.Tests.Plugins;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>The catalog tells the owner who lists a plugin and whether its signature holds.</summary>
public class PluginCatalogOriginTests
{
    private const string KeyId = "mk_test";
    private const string PublisherId = "00000000-0000-4000-8000-0000000000aa";

    private readonly TestSigningKey _key = new();
    private readonly Mock<IPluginRepository> _repository = new();
    private readonly Mock<IPluginRepositoryOrigin> _origin = new();

    private static PluginVersionEntry Version(string? signature, string checksum) =>
        new()
        {
            Version = "1.0.0",
            DownloadUrl = "https://example.test/radio-1.0.0.zip",
            Checksum = checksum,
            Signature = signature,
            KeyId = signature is null ? null : KeyId,
            Capabilities = ["network.fetch"],
        };

    private static PluginRepositoryEntry Entry(PluginVersionEntry version) =>
        new()
        {
            Id = Ulid.Parse("01J0000000000000000000000A"),
            Name = "Snapshot Radio",
            Description = "Stations.",
            PublisherId = PublisherId,
            Versions = [version],
        };

    private string SignatureFor(string checksum)
    {
        PluginVersionEntry unsigned = Version("to be signed", checksum);
        PluginIndexSignature subject = PluginIndexSignature.From(Entry(unsigned), unsigned)!;

        return _key.Sign(PluginSignatureSubject.Build(subject));
    }

    private JObject Listed(PluginRepositoryEntry entry, IPluginTrustedKeys? trustedKeys)
    {
        _repository.Setup(repository => repository.GetAvailablePlugins()).Returns([entry]);
        PluginRepositoryController controller = new(
            _repository.Object,
            Mock.Of<IPluginManager>(),
            Mock.Of<IStorageDriver>(),
            Mock.Of<IHttpClientFactory>(),
            new(
                new PluginRepositoryCatalogue(_repository.Object),
                Mock.Of<IPluginManifestSource>()
            ),
            _origin.Object,
            Mock.Of<IPluginRepositoryInstaller>(),
            trustedKeys: trustedKeys
        )
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
        OkObjectResult answer = (OkObjectResult)controller.Available();

        return (JObject)JObject.Parse(JsonConvert.SerializeObject(answer.Value))["data"]!.Single();
    }

    private static (string? Signature, string? KeyId) SignatureIn(JObject listed) =>
        (
            listed["versions"]![0]!["signature"]!.Value<string>(),
            listed["versions"]![0]!["key_id"]!.Value<string>()
        );

    [Fact]
    public void Available_SignedVersion_IsVerifiedAndNamesItsKey()
    {
        string checksum = new('a', 64);

        JObject listed = Listed(
            Entry(Version(SignatureFor(checksum), checksum)),
            _key.TrustedAs(KeyId)
        );

        SignatureIn(listed).Should().Be((PluginSignatureStatus.Verified, KeyId));
    }

    [Fact]
    public void Available_ChecksumChangedAfterSigning_IsFailedWhileVerifiedKeepsItsMeaning()
    {
        string signature = SignatureFor(new('a', 64));

        JObject listed = Listed(
            Entry(Version(signature, checksum: new('b', 64))),
            _key.TrustedAs(KeyId)
        );

        SignatureIn(listed).Should().Be((PluginSignatureStatus.Failed, null));
        listed["versions"]![0]!["verified"]!.Value<bool>().Should().BeTrue();
    }

    [Fact]
    public void Available_KeyThisServerDoesNotTrust_IsFailed()
    {
        string checksum = new('a', 64);

        JObject listed = Listed(
            Entry(Version(SignatureFor(checksum), checksum)),
            PluginTrustedKeys.None
        );

        SignatureIn(listed).Should().Be((PluginSignatureStatus.Failed, null));
    }

    [Fact]
    public void Available_NoSignature_IsUnsigned()
    {
        JObject listed = Listed(
            Entry(Version(signature: null, new('a', 64))),
            _key.TrustedAs(KeyId)
        );

        SignatureIn(listed).Should().Be((PluginSignatureStatus.Unsigned, null));
    }

    [Fact]
    public void Available_NamesTheRepositoryAndPublisherOfTheEntry()
    {
        PluginRepositoryEntry entry = Entry(Version(signature: null, new('a', 64)));
        _origin
            .Setup(origin => origin.ListedBy(entry))
            .Returns(
                new PluginRepositoryInfo { Name = "Example Index", Url = "https://example.test" }
            );
        _origin.Setup(origin => origin.IsFromOfficialMarketplace(entry)).Returns(true);

        JObject listed = Listed(entry, _key.TrustedAs(KeyId));

        listed["repository_name"]!.Value<string>().Should().Be("Example Index");
        listed["official_marketplace"]!.Value<bool>().Should().BeTrue();
        listed["publisher_id"]!.Value<string>().Should().Be(PublisherId);
    }

    private static PluginRepositoryEntry Indexed(string icon, string storeUrl) =>
        System.Text.Json.JsonSerializer.Deserialize<PluginRepositoryEntry>(
            $$"""
            {
              "id": "01J0000000000000000000000A",
              "name": "Snapshot Radio",
              "description": "Stations.",
              "category": "Music",
              "icon": "{{icon}}",
              "storeUrl": "{{storeUrl}}",
              "versions": []
            }
            """
        ) ?? throw new InvalidOperationException("The index entry did not parse.");

    [Fact]
    public void Available_NamesTheCategoryIconAndStorePageOfTheIndex()
    {
        JObject listed = Listed(
            Indexed("https://example.test/icon", "https://example.test/plugins/radio"),
            trustedKeys: null
        );

        listed.Value<string>("category").Should().Be("Music");
        listed.Value<string>("icon_url").Should().Be("https://example.test/icon");
        listed.Value<string>("store_url").Should().Be("https://example.test/plugins/radio");
    }

    [Theory]
    [InlineData("http://example.test/radio")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/plugins/radio")]
    public void Available_AnAddressThatIsNotHttps_IsLeftOut(string address)
    {
        JObject listed = Listed(Indexed(address, address), trustedKeys: null);

        listed["icon_url"]?.Type.Should().Be(JTokenType.Null);
        listed["store_url"]?.Type.Should().Be(JTokenType.Null);
        listed.ContainsKey("icon_url").Should().BeTrue();
        listed.ContainsKey("store_url").Should().BeTrue();
    }
}
