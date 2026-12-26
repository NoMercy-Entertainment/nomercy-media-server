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
using Moq;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.PluginPages;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class AdminPluginHostWritesDataTests
{
    private static readonly Ulid Plugin = Ulid.Parse("01JCCCCCCCCCCCCCCCCCCCCCCC");
    private const string Alpha = "Alpha";
    private const string Beta = "Beta";
    private const string Address = "https://example.test/index.json";

    private sealed class Repositories : IPluginRepositoryWrites
    {
        public List<PluginRepositoryInfo> Held { get; } =
        [
            new()
            {
                Name = Alpha,
                Url = Address,
                Trusted = false,
            },
        ];

        public int Refreshed { get; private set; }

        public Task<PluginWrite> Add(string? name, string? url, CancellationToken ct)
        {
            Held.Add(new() { Name = name!, Url = url! });
            return Task.FromResult(PluginWrite.Done("dashboard.plugins.repository_added"));
        }

        public Task<PluginWrite> Remove(string name, CancellationToken ct)
        {
            Held.RemoveAll(held => held.Name == name);
            return Task.FromResult(PluginWrite.Done("Removed"));
        }

        public Task<PluginWrite> SetTrust(string name, bool trusted, CancellationToken ct)
        {
            Held.Single(held => held.Name == name).Trusted = trusted;
            return Task.FromResult(PluginWrite.Done("Trust saved"));
        }

        public Task<PluginWrite> Refresh(CancellationToken ct)
        {
            Refreshed++;
            Held.Add(new() { Name = Beta, Url = Address });
            return Task.FromResult(PluginWrite.Done("Refreshed"));
        }
    }

    private sealed class Offline : IPluginOfflineWrites
    {
        private (bool, int) _mode = (false, 7);

        public (bool Enabled, int BundleValidityDays) Mode() => _mode;

        public PluginWrite SetMode(bool enabled, int bundleValidityDays)
        {
            _mode = (enabled, bundleValidityDays);
            return PluginWrite.Done("Saved");
        }
    }

    private sealed class LanDevices : IPluginLanDeviceWrites
    {
        private readonly List<PluginLanDeviceRow> _held = [];

        public IReadOnlyList<PluginLanDeviceRow> Devices(Ulid pluginId) => _held;

        public PluginWrite<PluginLanDeviceAdded> Add(Ulid pluginId, string? name)
        {
            _held.Add(new(pluginId, "dev1", name!, DateTimeOffset.UnixEpoch, false));
            return new(
                PluginWriteStatus.Done,
                "Added",
                new("dev1", name!, "secret", "http://lan.test/dev1")
            );
        }

        public PluginWrite Remove(Ulid pluginId, string deviceId)
        {
            int index = _held.FindIndex(held => held.DeviceId == deviceId);
            _held[index] = _held[index] with { Revoked = true };
            return PluginWrite.Done("Revoked");
        }
    }

    private static IPluginManager Installed()
    {
        Mock<IPluginManager> manager = new();
        manager
            .Setup(value => value.GetInstalledPlugins())
            .Returns([
                new PluginInfo
                {
                    Id = Plugin,
                    Name = "Lights",
                    Description = "Lights",
                    Version = new(1, 0),
                    Status = PluginStatus.Active,
                },
            ]);

        return manager.Object;
    }

    private static PluginRepositoriesPageController RepositoriesPage(
        Repositories writes,
        IPluginOfflineWrites offline,
        IChangePublisher publisher
    )
    {
        Mock<IPluginRepository> repository = new();
        repository.Setup(value => value.GetRepositories()).Returns(() => [.. writes.Held]);

        return new(repository.Object, writes, offline)
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.PluginsManage),
        };
    }

    private static RowActionRequest Row(string id, string action) =>
        new() { RowId = id, Action = action };

    [Fact]
    public async Task Add_ANewRepository_TheRepositoriesSlotListsItWithItsAddress()
    {
        Repositories writes = new();
        RecordingPublisher publisher = new();
        PluginRepositoriesPageController page = RepositoriesPage(writes, new Offline(), publisher);

        await page.Add(new("Gamma", "https://gamma.test/index.json"), default);

        NMDataTable? table = await page.Repositories(null);
        DashboardSlotReads
            .ById(table, "url")["repository_Gamma"]
            .Should()
            .Be("https://gamma.test/index.json");
        publisher.Sent<PluginRepositoryInfo>().Should().BeTrue(nameof(PluginRepositoryInfo));
    }

    [Fact]
    public async Task RefreshAll_AfterTheRefreshFindsARepository_TheRepositoriesSlotListsIt()
    {
        Repositories writes = new();
        RecordingPublisher publisher = new();
        PluginRepositoriesPageController page = RepositoriesPage(writes, new Offline(), publisher);

        await page.RefreshAll(default);

        DashboardPages
            .Column(await page.Repositories(null), "name")
            .Should()
            .BeEquivalentTo(Alpha, Beta);
        publisher.Sent<PluginRepositoryInfo>().Should().BeTrue(nameof(PluginRepositoryInfo));
    }

    [Fact]
    public async Task Act_TrustOfARepository_TheTrustedCellMatchesATrustedRow()
    {
        Repositories writes = new();
        writes.Held.Add(
            new()
            {
                Name = Beta,
                Url = Address,
                Trusted = true,
            }
        );
        RecordingPublisher publisher = new();
        PluginRepositoriesPageController page = RepositoriesPage(writes, new Offline(), publisher);
        Dictionary<string, string> before = DashboardSlotReads.ById(
            await page.Repositories(null),
            "trusted"
        );

        await page.Act(Row("repository_Alpha", PluginRepositoriesPageController.Trust));

        Dictionary<string, string> after = DashboardSlotReads.ById(
            await page.Repositories(null),
            "trusted"
        );
        before["repository_Alpha"].Should().NotBe(before["repository_Beta"]);
        after["repository_Alpha"].Should().Be(after["repository_Beta"]);
        publisher.Sent<PluginRepositoryInfo>().Should().BeTrue(nameof(PluginRepositoryInfo));
    }

    [Fact]
    public async Task Act_UntrustOfARepository_TheTrustedCellMatchesAnUntrustedRow()
    {
        Repositories writes = new();
        writes.Held.Add(
            new()
            {
                Name = Beta,
                Url = Address,
                Trusted = true,
            }
        );
        RecordingPublisher publisher = new();
        PluginRepositoriesPageController page = RepositoriesPage(writes, new Offline(), publisher);

        await page.Act(Row("repository_Beta", PluginRepositoriesPageController.Untrust));

        Dictionary<string, string> after = DashboardSlotReads.ById(
            await page.Repositories(null),
            "trusted"
        );
        after["repository_Beta"].Should().Be(after["repository_Alpha"]);
        publisher.Sent<PluginRepositoryInfo>().Should().BeTrue(nameof(PluginRepositoryInfo));
    }

    [Fact]
    public async Task Act_RemoveOfARepository_TheRepositoriesSlotNoLongerListsIt()
    {
        Repositories writes = new();
        writes.Held.Add(new() { Name = Beta, Url = Address });
        RecordingPublisher publisher = new();
        PluginRepositoriesPageController page = RepositoriesPage(writes, new Offline(), publisher);

        await page.Act(Row("repository_Alpha", PluginRepositoriesPageController.Remove));

        DashboardPages.Column(await page.Repositories(null), "name").Should().Equal(Beta);
        publisher.Sent<PluginRepositoryInfo>().Should().BeTrue(nameof(PluginRepositoryInfo));
    }

    [Fact]
    public async Task SetOfflineMode_TurnedOnForThirtyDays_TheOfflineFormShowsThoseValues()
    {
        RecordingPublisher publisher = new();
        Offline offline = new();
        PluginRepositoriesPageController page = RepositoriesPage(new(), offline, publisher);

        await page.SetOfflineMode(new(true, "30"));

        DashboardSlotReads.Strings(page.OfflineMode()).Should().Contain("30");
        offline.Mode().Should().Be((true, 30));
    }

    private static PluginLanDevicesPageController LanPage(
        LanDevices writes,
        IChangePublisher publisher
    ) =>
        new(Installed(), writes)
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.PluginsManage),
        };

    [Fact]
    public async Task Add_ALanDevice_TheDevicesSlotListsItByNameAndTheAnswerCarriesItsAddress()
    {
        RecordingPublisher publisher = new();
        PluginLanDevicesPageController page = LanPage(new(), publisher);

        WriteAnswer answer = await page.Add(new(Plugin.ToString(), "Living room"));

        DashboardPages.Column(await page.Devices(null), "name").Should().Equal("Living room");
        answer.Message!.Values.Should().BeEquivalentTo(new { address = "http://lan.test/dev1" });
        publisher.Sent<PluginLanDeviceRow>().Should().BeTrue(nameof(PluginLanDeviceRow));
    }

    [Fact]
    public async Task Act_RevokeOfALanDevice_TheDevicesSlotShowsItRevokedLikeNoOtherRow()
    {
        LanDevices writes = new();
        writes.Add(Plugin, "Living room");
        RecordingPublisher publisher = new();
        PluginLanDevicesPageController page = LanPage(writes, publisher);
        string before = DashboardPages.Column(await page.Devices(null), "revoked").Single();

        await page.Act(Row($"device_{Plugin}_dev1", PluginLanDevicesPageController.Revoke));

        DashboardPages.Column(await page.Devices(null), "revoked").Single().Should().NotBe(before);
        publisher.Sent<PluginLanDeviceRow>().Should().BeTrue(nameof(PluginLanDeviceRow));
    }
}
