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
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardStorageDataTests
{
    private static readonly Ulid UserDriver = Ulid.NewUlid();
    private static readonly Ulid SystemDriver = Ulid.NewUlid();

    private static Mock<IStorageUsage> Usage(long? free)
    {
        Mock<IStorageUsage> usage = new();
        usage
            .Setup(u => u.Report(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new UsageReport(
                    [
                        new UsagePart("images", "cache", 500, 200),
                        new UsagePart("database", "data", 9000, 0),
                        new UsagePart("logs", "data", 70, 70),
                    ],
                    free
                )
            );
        usage
            .Setup(u => u.Settings())
            .Returns(
                new StorageSettingsPatch
                {
                    DatabaseHour = 3,
                    FailedJobRetentionDays = 14,
                    BackupRetainCount = 5,
                    ImageCacheMaxMegabytes = 2048,
                    ImageCacheOrphanGraceDays = 9,
                    ImageCacheHour = 4,
                    BackupPruneHandMadeCopies = true,
                }
            );
        return usage;
    }

    private static DriverView Driver(Ulid id, string name, bool isSystem) =>
        new(
            id,
            name,
            "local",
            null,
            false,
            isSystem,
            0,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch
        );

    [Fact]
    public async Task Parts_StorageManageRight_ListsPartsLargestFirstWithTheirSizes()
    {
        StorageUsagePageController page = new(Usage(null).Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.StorageManage),
        };

        NMDataTable? table = await page.Parts(null);

        DashboardPages.Ids(table).Should().Equal("database", "images", "logs");
        DashboardSlotReads
            .ById(table, "reclaimable")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["database"] = "0",
                    ["images"] = "200",
                    ["logs"] = "70",
                }
            );
    }

    [Fact]
    public async Task Parts_NoStorageManageRight_ReturnsNothing()
    {
        StorageUsagePageController page = new(Usage(null).Object)
        {
            ControllerContext = DashboardPages.As(),
        };

        (await page.Parts(null)).Should().BeNull();
    }

    [Fact]
    public async Task Disk_FreeSpaceKnown_ReturnsTheFreeBytes()
    {
        StorageUsagePageController page = new(Usage(123456).Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.StorageManage),
        };

        NMDataTable? table = await page.Disk();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(new Dictionary<string, string> { ["free"] = "123456" });
    }

    [Fact]
    public async Task Disk_FreeSpaceUnknown_ReturnsNoRows()
    {
        StorageUsagePageController page = new(Usage(null).Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.StorageManage),
        };

        NMDataTable? table = await page.Disk();

        DashboardPages.Ids(table).Should().BeEmpty();
    }

    [Fact]
    public void CleanupAction_AnyCaller_OffersTheHandMadeCopiesToggleOff()
    {
        StorageUsagePageController page = new(Usage(null).Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.StorageManage),
        };

        NMContainer form = page.CleanupAction();

        DashboardSlotReads
            .FieldValues(form)
            .Should()
            .Equal(new Dictionary<string, string> { ["include_hand_made_copies"] = "False" });
    }

    [Fact]
    public void Settings_StorageManageRight_ShowsTheCurrentMaintenanceSettings()
    {
        StorageUsagePageController page = new(Usage(null).Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.StorageManage),
        };

        NMContainer form = page.Settings();

        DashboardSlotReads
            .FieldValues(form)
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["database_hour"] = "3",
                    ["failed_job_retention_days"] = "14",
                    ["backup_retain_count"] = "5",
                    ["image_cache_max_megabytes"] = "2048",
                    ["image_cache_orphan_grace_days"] = "9",
                    ["image_cache_hour"] = "4",
                    ["backup_prune_hand_made_copies"] = "True",
                }
            );
    }

    [Fact]
    public async Task Editor_DriversManageRight_OffersNewAndTheUsersDriversButNotTheSystemOne()
    {
        Mock<IDriverWrites> writes = new();
        writes
            .Setup(w => w.List(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                Driver(UserDriver, "Nas share", false),
                Driver(SystemDriver, "Built in", true),
            ]);
        writes.Setup(w => w.Types()).Returns(["local", "smb"]);
        StoragePageController page = new(writes.Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.DriversManage),
        };

        NMContainer? form = await page.Editor();

        DashboardSlotReads
            .Strings(form)
            .Should()
            .Contain("dashboard.storage.new_driver")
            .And.Contain("Nas share")
            .And.Contain(UserDriver.ToString())
            .And.Contain("smb");
        DashboardSlotReads
            .Json(form)
            .Should()
            .NotContain("Built in")
            .And.NotContain(SystemDriver.ToString());
        DashboardSlotReads
            .FieldValues(form)
            .Keys.Should()
            .Equal("id", "name", "type", "config", "access_key", "secret_key");
    }

    [Fact]
    public async Task Editor_NoDriversManageRight_ReturnsNothing()
    {
        StoragePageController page = new(Mock.Of<IDriverWrites>())
        {
            ControllerContext = DashboardPages.As(),
        };

        (await page.Editor()).Should().BeNull();
    }

    [Fact]
    public async Task Settings_ConfigurationPage_ShowsTheStoredServerSettings()
    {
        Mock<IConfigurationWrites> writes = new();
        writes
            .Setup(w => w.Read(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new ServerSettings
                {
                    Name = "Den",
                    InternalPort = 7636,
                    ExternalPort = 7637,
                    LibraryWorkers = 2,
                    EncoderWorkers = 3,
                    Swagger = true,
                    AllowAdultContent = false,
                }
            );
        ConfigurationPageController page = new(writes.Object)
        {
            ControllerContext = DashboardPages.As(),
        };

        NMContainer form = await page.Settings();

        Dictionary<string, string> values = DashboardSlotReads.FieldValues(form);
        values["name"].Should().Be("Den");
        values["internal_port"].Should().Be("7636");
        values["external_port"].Should().Be("7637");
        values["library_workers"].Should().Be("2");
        values["encoder_workers"].Should().Be("3");
        values["swagger"].Should().Be("True");
        values["allow_adult_content"].Should().Be("False");
        values["music_workers"].Should().Be("0");
    }
}
