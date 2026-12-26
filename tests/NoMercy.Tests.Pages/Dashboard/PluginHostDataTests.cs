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
using Moq;
using NoMercy.Authorization;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.PluginPages;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class PluginHostDataTests
{
    private static readonly Ulid Alpha = Ulid.NewUlid();
    private static readonly Ulid Beta = Ulid.NewUlid();

    private static PluginInfo Installed(
        Ulid id,
        string name,
        string version,
        PluginCapabilities? capabilities = null
    ) =>
        new()
        {
            Id = id,
            Name = name,
            Description = $"About {name}",
            Version = Version.Parse(version),
            Status = PluginStatus.Active,
            Capabilities = capabilities,
        };

    private static IPluginManager Manager(params PluginInfo[] installed)
    {
        Mock<IPluginManager> manager = new();
        manager.Setup(value => value.GetInstalledPlugins()).Returns(installed);

        return manager.Object;
    }

    private static PluginRepositoryEntry Entry(Ulid id, string name, params string[] versions) =>
        new()
        {
            Id = id,
            Name = name,
            Description = $"About {name}",
            Author = "Someone",
            Versions =
            [
                .. versions.Select(version => new PluginVersionEntry
                {
                    Version = version,
                    DownloadUrl = "https://example.com/p.zip",
                }),
            ],
        };

    private static Microsoft.AspNetCore.Mvc.ControllerContext Context(params string[] rights) =>
        DashboardPages.As(rights);

    private static Microsoft.AspNetCore.Mvc.ControllerContext ManagerContext() =>
        Context(MediaPermissionKeys.PluginsManage);

    [Fact]
    public async Task Catalogue_TwoPluginsOffered_ListsThemByNameWithNewestAndInstalledVersion()
    {
        // The latest version is the one an install takes, so the page asks the installer.
        Mock<IPluginInstallWrites> installs = new();
        installs
            .Setup(value => value.Latest(It.IsAny<PluginRepositoryEntry>()))
            .Returns(
                (PluginRepositoryEntry entry) =>
                    PluginVersionRules.Newest(entry, PluginChannels.Default)
            );
        Mock<IPluginRepository> repository = new();
        repository
            .Setup(value => value.GetAvailablePlugins())
            .Returns([
                Entry(Beta, "Beta", "1.0.0"),
                Entry(Alpha, "Alpha", "1.0.0", "1.10.0", "1.2.0"),
            ]);
        PluginCataloguePageController page = new(
            repository.Object,
            Manager(Installed(Alpha, "Alpha", "1.2.0")),
            installs.Object
        )
        {
            ControllerContext = ManagerContext(),
        };

        NMDataTable? table = await page.Catalogue(null);

        DashboardPages.Ids(table).Should().Equal($"plugin_{Alpha}", $"plugin_{Beta}");
        DashboardPages.Column(table, "latest").Should().Equal("1.10.0", "1.0.0");
        DashboardPages.Column(table, "installed").Should().Equal("1.2.0", "");
        DashboardPages.Column(table, "author").Should().Equal("Someone", "Someone");
    }

    [Fact]
    public async Task Catalogue_NoPluginsManageRight_ReturnsNothing()
    {
        PluginCataloguePageController page = new(
            Mock.Of<IPluginRepository>(),
            Manager(),
            Mock.Of<IPluginInstallWrites>()
        )
        {
            ControllerContext = Context(),
        };

        (await page.Catalogue(null)).Should().BeNull();
    }

    [Fact]
    public async Task Devices_TwoPluginsWithDevices_ListsEveryDeviceOfEveryInstalledPlugin()
    {
        Mock<IPluginLanDeviceWrites> devices = new();
        devices
            .Setup(value => value.Devices(Alpha))
            .Returns([new(Alpha, "d1", "Kitchen tablet", DateTimeOffset.UnixEpoch, false)]);
        devices
            .Setup(value => value.Devices(Beta))
            .Returns([new(Beta, "d2", "Bedroom phone", DateTimeOffset.UnixEpoch, true)]);
        PluginLanDevicesPageController page = new(
            Manager(Installed(Alpha, "Alpha", "1.0.0"), Installed(Beta, "Beta", "1.0.0")),
            devices.Object
        )
        {
            ControllerContext = ManagerContext(),
        };

        NMDataTable? table = await page.Devices(null);

        DashboardPages.Ids(table).Should().Equal($"device_{Beta}_d2", $"device_{Alpha}_d1");
        DashboardPages.Column(table, "name").Should().Equal("Bedroom phone", "Kitchen tablet");
        DashboardPages.Column(table, "plugin").Should().Equal(Beta.ToString(), Alpha.ToString());
    }

    [Fact]
    public async Task Devices_NoPluginsManageRight_ReturnsNothing()
    {
        PluginLanDevicesPageController page = new(Manager(), Mock.Of<IPluginLanDeviceWrites>())
        {
            ControllerContext = Context(),
        };

        (await page.Devices(null)).Should().BeNull();
    }

    private static PluginShowPageController Show(IPluginManager plugins, params string[] rights) =>
        new(
            plugins,
            Mock.Of<IPluginRepository>(),
            Mock.Of<IPluginRequestSource>(),
            Mock.Of<IPluginGrantWrites>(),
            Mock.Of<IPluginWrites>(),
            Mock.Of<IPluginInstallWrites>()
        )
        {
            ControllerContext = Context(rights),
        };

    private static PluginCapabilities Mounts() =>
        new()
        {
            Ui = new()
            {
                Mounts =
                [
                    new()
                    {
                        Section = PluginUiSection.Dashboard,
                        Label = "Status",
                        Route = "status",
                    },
                    new()
                    {
                        Section = PluginUiSection.Music,
                        Label = "Player",
                        Route = "player",
                    },
                    new()
                    {
                        Section = "unheard-of",
                        Label = "Extra",
                        Route = "/extra",
                    },
                ],
            },
        };

    [Fact]
    public async Task Mounts_PluginWithThreeMounts_ListsTheOwnerScreensAndLeavesTheMusicOneOut()
    {
        PluginShowPageController page = Show(
            Manager(Installed(Alpha, "Alpha", "1.0.0", Mounts())),
            MediaPermissionKeys.PluginsManage
        );

        NMDataTable? table = await page.Mounts(Alpha.ToString(), null);

        DashboardPages.Column(table, "label").Should().Equal("Extra", "Status");
        DashboardPages
            .Column(table, "link")
            .Should()
            .Equal(
                $"{PluginRoutes.PrefixFor(PluginUiSection.Addon, Alpha)}/extra",
                $"{PluginRoutes.PrefixFor(PluginUiSection.Dashboard, Alpha)}/status"
            );
    }

    [Fact]
    public async Task Mounts_NoPluginsManageRight_ReturnsNothing()
    {
        PluginShowPageController page = Show(Manager(Installed(Alpha, "Alpha", "1.0.0", Mounts())));

        (await page.Mounts(Alpha.ToString(), null)).Should().BeNull();
    }

    [Fact]
    public void Controls_PluginsManageRight_OffersSevenControlsEachCarryingThePluginId()
    {
        PluginShowPageController page = Show(Manager(), MediaPermissionKeys.PluginsManage);

        NMContainer? controls = page.Controls(Alpha.ToString());

        List<string> words = DashboardSlotReads.Strings(controls);
        words
            .Should()
            .Contain([
                "common.enable",
                "common.disable",
                "common.restart",
                "dashboard.plugins.approve",
                "dashboard.plugins.give_consent",
                "dashboard.plugins.withdraw_consent",
                "common.update",
            ]);
        words.Count(word => word == Alpha.ToString()).Should().Be(7);
    }

    [Fact]
    public void Controls_NoPluginsManageRight_ReturnsNothing()
    {
        Show(Manager()).Controls(Alpha.ToString()).Should().BeNull();
    }

    private static PluginRepositoriesPageController Repositories(
        IPluginRepository repository,
        IPluginOfflineWrites? offline = null,
        params string[] rights
    ) =>
        new(
            repository,
            Mock.Of<IPluginRepositoryWrites>(),
            offline ?? Mock.Of<IPluginOfflineWrites>()
        )
        {
            ControllerContext = Context(rights),
        };

    [Fact]
    public async Task Repositories_TwoRepositories_ListsThemByNameWithTheirAddressAndTrust()
    {
        Mock<IPluginRepository> repository = new();
        repository
            .Setup(value => value.GetRepositories())
            .Returns([
                new()
                {
                    Name = "Zed",
                    Url = "https://zed.example/index.json",
                    Enabled = false,
                },
                new()
                {
                    Name = "Official",
                    Url = "https://official.example/index.json",
                    Trusted = true,
                },
            ]);

        NMDataTable? table = await Repositories(
                repository.Object,
                null,
                MediaPermissionKeys.PluginsManage
            )
            .Repositories(null);

        DashboardPages.Ids(table).Should().Equal("repository_Official", "repository_Zed");
        DashboardPages
            .Column(table, "url")
            .Should()
            .Equal("https://official.example/index.json", "https://zed.example/index.json");
        DashboardSlotReads
            .ById(table, "trusted")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["repository_Official"] = "true",
                    ["repository_Zed"] = "false",
                }
            );
    }

    [Fact]
    public async Task Repositories_NoPluginsManageRight_ReturnsNothing()
    {
        (await Repositories(Mock.Of<IPluginRepository>()).Repositories(null)).Should().BeNull();
    }

    [Fact]
    public void Refresh_Always_ReturnsTheRefreshButtonThatPostsToTheRefreshRoute()
    {
        NMButton button = Repositories(Mock.Of<IPluginRepository>()).Refresh();

        List<string> words = DashboardSlotReads.Strings(button);
        words
            .Should()
            .Contain([
                "dashboard.plugins.refresh_repositories",
                "/pages/dashboard/plugins/repositories/refresh",
            ]);
    }

    [Fact]
    public void OfflineMode_ModeSavedAsOnForNineDays_ShowsTheSwitchOnAndNineDays()
    {
        Mock<IPluginOfflineWrites> offline = new();
        offline.Setup(value => value.Mode()).Returns((true, 9));

        NMContainer form = Repositories(Mock.Of<IPluginRepository>(), offline.Object).OfflineMode();

        OfflineFields(form).Should().Be((true, "9"));
    }

    private static (bool Enabled, string Days) OfflineFields(NMContainer form)
    {
        JsonElement items = JsonSerializer.SerializeToElement(form).GetProperty("Items");
        bool enabled = items[0]
            .GetProperty("Props")
            .GetProperty("Field")
            .GetProperty("Value")
            .GetBoolean();
        string days = items[1].GetProperty("Props").GetProperty("Value").GetString()!;

        return (enabled, days);
    }

    [Fact]
    public void OfflineMode_ModeSavedAsOff_ShowsTheSwitchOffAndTheSavedDays()
    {
        Mock<IPluginOfflineWrites> offline = new();
        offline.Setup(value => value.Mode()).Returns((false, 30));

        NMContainer form = Repositories(Mock.Of<IPluginRepository>(), offline.Object).OfflineMode();

        OfflineFields(form).Should().Be((false, "30"));
    }
}
