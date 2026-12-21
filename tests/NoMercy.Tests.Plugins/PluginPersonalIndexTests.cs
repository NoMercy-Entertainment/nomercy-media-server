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
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using Xunit;

namespace NoMercy.Tests.Plugins;

public class PluginPersonalIndexTests : IDisposable
{
    private const string PublicIndex = "https://api.nomercy.tv/v1/marketplace/index.json";
    private const string PersonalIndex =
        "https://api.nomercy.tv/v1/marketplace/server/plugins/index.json?id=00000000-0000-4000-8000-000000000001";
    private const string OwnerToken = "owner-token";

    private static readonly Ulid SharedPluginId = Ulid.NewUlid();
    private static readonly Ulid PrivatePluginId = Ulid.NewUlid();

    private readonly string _tempDir = Path.Combine(
        Path.GetTempPath(),
        "nomercy-personal-index-tests-" + Ulid.NewUlid()
    );

    public PluginPersonalIndexTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class IndexHandler(
        string publicBody,
        Func<HttpRequestMessage, HttpResponseMessage> personal
    ) : HttpMessageHandler
    {
        public List<(string Url, string? Authorization)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests.Add(
                (request.RequestUri!.ToString(), request.Headers.Authorization?.ToString())
            );

            return Task.FromResult(
                request.RequestUri.ToString() == PublicIndex
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(publicBody),
                    }
                    : personal(request)
            );
        }
    }

    private static string IndexOf(params PluginRepositoryEntry[] plugins) =>
        JsonSerializer.Serialize(
            new PluginRepositoryManifest { Name = "Example", Plugins = [.. plugins] }
        );

    private static PluginVersionEntry VersionOf(
        string version,
        string channel = PluginChannels.Stable
    ) =>
        new()
        {
            Version = version,
            DownloadUrl = $"https://example.test/{version}.zip",
            Channel = channel,
            Signature = $"signature-of-{version}",
            KeyId = "key-1",
        };

    private static PluginRepositoryEntry ListingOf(Ulid id, params PluginVersionEntry[] versions) =>
        new()
        {
            Id = id,
            Name = "Example",
            Description = "A made-up plugin",
            Versions = [.. versions],
        };

    private static HttpResponseMessage Ok(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private async Task<PluginRepository> RefreshedAsync(
        IndexHandler handler,
        ILogger logger,
        string? token = OwnerToken
    )
    {
        IStorageDriver driver = TestStorageHelper.CreateBackend();
        PluginRepository repository = new(
            new HttpClient(handler),
            logger,
            _tempDir,
            new LocalStorage(driver, new([_tempDir], driver)),
            new PluginPersonalIndex(() => new Uri(PersonalIndex), () => token)
        );

        await repository.LoadRepositoriesFromDiskAsync();
        await repository.RefreshAsync();

        return repository;
    }

    [Fact]
    public async Task A_version_the_public_index_lacks_is_added_once_to_the_listing()
    {
        IndexHandler handler = new(
            IndexOf(ListingOf(SharedPluginId, VersionOf("1.0.0"))),
            _ =>
                Ok(
                    IndexOf(
                        ListingOf(
                            SharedPluginId,
                            VersionOf("1.0.0"),
                            VersionOf("1.1.0-beta.1", PluginChannels.Beta)
                        )
                    )
                )
        );

        PluginRepository repository = await RefreshedAsync(handler, new ListLogger());

        repository
            .GetAvailablePlugins()
            .Should()
            .ContainSingle()
            .Which.Versions.Select(version => version.Version)
            .Should()
            .Equal("1.0.0", "1.1.0-beta.1");
    }

    [Fact]
    public async Task A_merged_version_keeps_the_signature_and_channel_its_index_published()
    {
        IndexHandler handler = new(
            IndexOf(ListingOf(SharedPluginId, VersionOf("1.0.0"))),
            _ =>
                Ok(
                    IndexOf(
                        ListingOf(SharedPluginId, VersionOf("1.1.0-beta.1", PluginChannels.Beta))
                    )
                )
        );

        PluginRepository repository = await RefreshedAsync(handler, new ListLogger());

        PluginVersionEntry merged = repository.FindVersion(SharedPluginId, "1.1.0-beta.1")!;
        (merged.Signature, merged.KeyId, merged.Channel)
            .Should()
            .Be(("signature-of-1.1.0-beta.1", "key-1", PluginChannels.Beta));
    }

    [Fact]
    public async Task A_listing_only_the_personal_index_has_is_offered_by_the_official_marketplace()
    {
        IndexHandler handler = new(
            IndexOf(ListingOf(SharedPluginId, VersionOf("1.0.0"))),
            _ => Ok(IndexOf(ListingOf(PrivatePluginId, VersionOf("0.1.0"))))
        );

        PluginRepository repository = await RefreshedAsync(handler, new ListLogger());

        PluginRepositoryEntry privateListing = repository.FindPlugin(PrivatePluginId)!;
        repository.IsFromOfficialMarketplace(privateListing).Should().BeTrue();
        repository.GetAvailablePlugins().Select(entry => entry.Id).Should().HaveCount(2);
    }

    [Fact]
    public async Task The_owner_token_goes_to_the_personal_index_only()
    {
        IndexHandler handler = new(
            IndexOf(ListingOf(SharedPluginId, VersionOf("1.0.0"))),
            _ => Ok(IndexOf())
        );

        await RefreshedAsync(handler, new ListLogger());

        handler
            .Requests.Should()
            .BeEquivalentTo([
                (PublicIndex, (string?)null),
                (PersonalIndex, $"Bearer {OwnerToken}"),
            ]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_refused_personal_fetch_keeps_the_public_catalog_and_warns_once(
        HttpStatusCode status
    )
    {
        ListLogger logger = new();
        IndexHandler handler = new(
            IndexOf(ListingOf(SharedPluginId, VersionOf("1.0.0"))),
            _ => new HttpResponseMessage(status)
        );

        PluginRepository repository = await RefreshedAsync(handler, logger);

        repository
            .GetAvailablePlugins()
            .Should()
            .ContainSingle()
            .Which.Id.Should()
            .Be(SharedPluginId);
        logger.Entries.Count(entry => entry.Level == LogLevel.Warning).Should().Be(1);
    }

    [Fact]
    public async Task An_unreachable_personal_index_keeps_the_public_catalog_and_warns_once()
    {
        ListLogger logger = new();
        IndexHandler handler = new(
            IndexOf(ListingOf(SharedPluginId, VersionOf("1.0.0"))),
            _ => throw new HttpRequestException("offline")
        );

        PluginRepository repository = await RefreshedAsync(handler, logger);

        repository.GetAvailablePlugins().Should().ContainSingle();
        logger.Entries.Count(entry => entry.Level == LogLevel.Warning).Should().Be(1);
    }

    [Fact]
    public async Task A_server_with_no_owner_token_asks_only_for_the_public_index()
    {
        ListLogger logger = new();
        IndexHandler handler = new(
            IndexOf(ListingOf(SharedPluginId, VersionOf("1.0.0"))),
            _ => Ok(IndexOf())
        );

        await RefreshedAsync(handler, logger, token: null);

        handler.Requests.Select(request => request.Url).Should().Equal(PublicIndex);
        logger.Entries.Should().BeEmpty();
    }
}
