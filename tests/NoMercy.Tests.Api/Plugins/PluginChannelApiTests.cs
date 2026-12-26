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
using Microsoft.AspNetCore.Mvc;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Dependencies;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Sideload;
using NoMercy.Storage;
using NoMercy.Tests.Api.Dashboard;
using Xunit;

namespace NoMercy.Tests.Api.Plugins;

public class PluginChannelApiTests
{
    private static readonly Ulid PluginId = Ulid.NewUlid();
    private readonly Dictionary<Ulid, string> _choices = [];
    private readonly Mock<IPluginInstallSourceStore> _sources = new();
    private readonly Mock<IPluginManager> _manager = new();

    public PluginChannelApiTests()
    {
        _sources
            .Setup(store => store.ChannelOf(It.IsAny<Ulid>()))
            .Returns((Ulid id) => _choices.GetValueOrDefault(id, PluginChannels.Default));
        _sources
            .Setup(store => store.SetChannel(It.IsAny<Ulid>(), It.IsAny<string>()))
            .Callback((Ulid id, string channel) => _choices[id] = channel);
        _manager.Setup(m => m.GetInstalledPlugins()).Returns([Installed("1.0.0")]);
    }

    private static PluginInfo Installed(string label) =>
        new()
        {
            Id = PluginId,
            Name = "Example",
            Description = "A made-up plugin",
            Version = new(1, 0, 0),
            VersionLabel = label,
            Status = PluginStatus.Active,
        };

    private PluginController Plugins()
    {
        Mock<IPluginConsentService> consent = new();
        consent
            .Setup(service => service.ConsentedCapabilities(It.IsAny<Ulid>()))
            .Returns((PluginCapabilities?)null);
        Mock<IPluginGrantStore> grants = new();
        grants.Setup(store => store.HeldBy(It.IsAny<Ulid>())).Returns([]);

        return new(
            _manager.Object,
            consent.Object,
            grants.Object,
            Mock.Of<NoMercy.Pages.Dashboard.Actions.IPluginWrites>(),
            Mock.Of<IPluginRestartAdvisor>(),
            Mock.Of<IStorageDriver>(),
            Mock.Of<IPluginDeveloperModeSource>(),
            installSources: _sources.Object
        );
    }

    private static PluginRepositoryEntry Entry(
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
                    DownloadUrl = $"https://example.com/{version.Version}.zip",
                    Channel = version.Channel,
                }),
            ],
        };

    private PluginRepositoryController Repository(
        PluginRepositoryEntry entry,
        Mock<IPluginRepositoryInstaller>? installer = null
    )
    {
        Mock<IPluginRepository> repository = new();
        repository.Setup(r => r.GetAvailablePlugins()).Returns([entry]);
        repository.Setup(r => r.FindPlugin(entry.Id)).Returns(entry);
        repository
            .Setup(r => r.FindVersion(entry.Id, It.IsAny<string>()))
            .Returns((Ulid _, string version) => entry.Versions.First(v => v.Version == version));

        Mock<IStorageDriver> storage = new();
        storage
            .Setup(driver => driver.CombinePath(It.IsAny<string>(), It.IsAny<string[]>()))
            .Returns(
                (string parent, string[] segments) =>
                    string.Join(
                        '/',
                        [
                            parent,
                            .. segments,
                        ]
                    )
            );
        storage
            .Setup(driver => driver.OpenWrite(It.IsAny<string>(), It.IsAny<bool>()))
            .Returns(() => new MemoryStream());

        Mock<IHttpClientFactory> http = new();
        http.Setup(factory => factory.CreateClient(It.IsAny<string>()))
            .Returns(() => new(new ZipHandler()));

        return PluginControllers.Repository(
            repository.Object,
            _manager.Object,
            storage.Object,
            http.Object,
            installer: installer?.Object,
            installSources: _sources.Object
        );
    }

    private sealed class ZipHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    RequestMessage = request,
                    Content = new ByteArrayContent([0x50, 0x4B, 0x03, 0x04, 0x00]),
                }
            );
    }

    private static JObject Wire(object? value) => JObject.Parse(JsonConvert.SerializeObject(value));

    [Fact]
    public void SetChannel_Beta_StoresTheChoiceAndAnswersWithIt()
    {
        IActionResult result = Plugins().SetChannel(PluginId, new() { Channel = "beta" });

        result.Should().BeOfType<OkObjectResult>();
        Wire(((OkObjectResult)result).Value)["data"]!["channel"]!
            .Value<string>()
            .Should()
            .Be("beta");
        _choices[PluginId].Should().Be("beta");
    }

    [Fact]
    public void SetChannel_PluginNotInstalled_Answers404AndStoresNothing()
    {
        IActionResult result = Plugins().SetChannel(Ulid.NewUlid(), new() { Channel = "beta" });

        ((ObjectResult)result).StatusCode.Should().Be(404);
        _choices.Should().BeEmpty();
    }

    [Theory]
    [InlineData("nightly")]
    [InlineData("")]
    [InlineData(null)]
    public void SetChannel_UnknownChannel_Answers422WithTheCodeAndStoresNothing(string? channel)
    {
        IActionResult result = Plugins().SetChannel(PluginId, new() { Channel = channel });

        ObjectResult refused = result.Should().BeAssignableTo<ObjectResult>().Subject;
        refused.StatusCode.Should().Be(422);
        Wire(refused.Value).ToString().Should().Contain("PLUGIN_CHANNEL_UNKNOWN:");
        _choices.Should().BeEmpty();
    }

    [Fact]
    public void Show_InstalledPlugin_CarriesTheChosenChannelAndTheFullVersion()
    {
        _manager.Setup(m => m.GetInstalledPlugins()).Returns([Installed("1.0.0-beta.2")]);
        _choices[PluginId] = "beta";

        JObject data = (JObject)Wire(((OkObjectResult)Plugins().Show(PluginId)).Value)["data"]!;

        data["channel"]!.Value<string>().Should().Be("beta");
        data["version"]!.Value<string>().Should().Be("1.0.0-beta.2");
    }

    [Fact]
    public void Show_NothingChosen_ReportsStable()
    {
        JObject data = (JObject)Wire(((OkObjectResult)Plugins().Show(PluginId)).Value)["data"]!;

        data["channel"]!.Value<string>().Should().Be("stable");
    }

    [Fact]
    public void Available_EachVersionNamesItsChannelAndTheEntryTheChosenOne()
    {
        PluginRepositoryEntry entry = Entry(("1.0.0", "stable"), ("1.1.0-beta.1", "beta"));
        _choices[PluginId] = "beta";

        JObject listed = (JObject)
            Wire(((OkObjectResult)Repository(entry).Available()).Value)["data"]![0]!;

        listed["channel"]!.Value<string>().Should().Be("beta");
        listed["versions"]!
            .Select(version => version["channel"]!.Value<string>())
            .Should()
            .BeEquivalentTo("stable", "beta");
    }

    [Fact]
    public void Available_StableChoice_OffersNoBetaAsUpdate()
    {
        PluginRepositoryEntry entry = Entry(("1.0.0", "stable"), ("1.1.0-beta.1", "beta"));

        JObject listed = (JObject)
            Wire(((OkObjectResult)Repository(entry).Available()).Value)["data"]![0]!;

        listed["update_available"]!.Value<bool>().Should().BeFalse();
        listed["latest_version"]!.Value<string>().Should().Be("1.0.0");
    }

    [Fact]
    public void Available_ListingWithOnlyABeta_OffersThatBeta()
    {
        PluginRepositoryEntry entry = Entry(("0.10.0", "beta"), ("0.11.0", "beta"));

        JObject listed = (JObject)
            Wire(((OkObjectResult)Repository(entry).Available()).Value)["data"]![0]!;

        listed["latest_version"]!.Value<string>().Should().Be("0.11.0");
        listed["has_release"]!.Value<bool>().Should().BeTrue();
        listed["channel"]!.Value<string>().Should().Be("beta");
    }

    [Fact]
    public async Task Install_ListingWithOnlyABetaAndNoVersionNamed_InstallsThatBeta()
    {
        PluginRepositoryEntry entry = Entry(("0.11.0", "beta"));

        IActionResult result = await Repository(entry)
            .Install(PluginId, version: null, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        _choices[PluginId].Should().Be("beta");
    }

    [Fact]
    public async Task Install_BetaVersionChosenByHand_SetsTheChoiceToBeta()
    {
        PluginRepositoryEntry entry = Entry(("1.0.0", "stable"), ("1.1.0-beta.1", "beta"));

        IActionResult result = await Repository(entry)
            .Install(PluginId, "1.1.0-beta.1", CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        _choices[PluginId].Should().Be("beta");
    }

    [Fact]
    public async Task Install_StableVersionByHand_LeavesTheChoiceAlone()
    {
        PluginRepositoryEntry entry = Entry(("1.0.0", "stable"), ("1.1.0-beta.1", "beta"));

        _choices[PluginId] = "beta";

        await Repository(entry).Install(PluginId, "1.0.0", CancellationToken.None);

        _choices[PluginId].Should().Be("beta");
    }

    [Fact]
    public async Task Install_VersionOnAnUnknownChannel_Answers422AndInstallsNothing()
    {
        PluginRepositoryEntry entry = Entry(("2.0.0-nightly.1", "nightly"));
        Mock<IPluginRepositoryInstaller> installer = new();

        IActionResult result = await Repository(entry, installer)
            .Install(PluginId, "2.0.0-nightly.1", CancellationToken.None);

        ((ObjectResult)result).StatusCode.Should().Be(422);
        installer.VerifyNoOtherCalls();
    }
}
