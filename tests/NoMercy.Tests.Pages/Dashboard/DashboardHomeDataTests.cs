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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Dto;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardHomeDataTests
{
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-0000000000c3");
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);
    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static void Seed(MediaContext context)
    {
        context.Users.Add(
            new User
            {
                Id = Other,
                Name = "Ann",
                Email = "ann@example.test",
                Allowed = true,
            }
        );
        context.Devices.Add(
            new DeviceData
            {
                Id = Ulid.NewUlid(),
                DeviceId = "device-phone",
                Name = "Phone",
                Type = "web",
                Os = "Linux",
                Browser = "Firefox",
                Version = "1.0",
                Ip = "192.0.2.10",
                Fingerprint = "fp-phone",
                CreatedAt = Now,
            }
        );
        context.InboxItems.AddRange(
            new InboxItem { Id = Ulid.NewUlid(), SourcePath = "/in/a.mkv" },
            new InboxItem { Id = Ulid.NewUlid(), SourcePath = "/in/b.mkv" },
            new InboxItem { Id = Ulid.NewUlid(), SourcePath = "/in/c.mkv" }
        );
        context.ActivityLogs.AddRange(
            DashboardSlotReads.Logged("play-old", BudgetDatabase.Caller, 1),
            DashboardSlotReads.Logged("play-new", BudgetDatabase.Caller, 5),
            DashboardSlotReads.Logged("play-other", Other, 3)
        );
    }

    private static ServerFacts Facts() =>
        new("Living room", ["cpu"], ["gpu"], "Linux", "x64", "1.2.3", Now, true);

    [Fact]
    public async Task Server_ServerInfoRight_ListsNameVersionSystemAndArchitecture()
    {
        Mock<IServerStatus> status = new();
        status.Setup(s => s.Info(It.IsAny<CancellationToken>())).ReturnsAsync(Facts());
        HomePageController page = new(
            status.Object,
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerInfo),
        };

        NMDataTable? table = await page.Server();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["arch"] = "x64",
                    ["server"] = "Living room",
                    ["os"] = "Linux",
                    ["version"] = "1.2.3",
                }
            );
    }

    [Fact]
    public async Task Server_NoServerInfoRight_ReturnsNothing()
    {
        Mock<IServerStatus> status = new();
        status.Setup(s => s.Info(It.IsAny<CancellationToken>())).ReturnsAsync(Facts());
        HomePageController page = new(
            status.Object,
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(),
        };

        (await page.Server()).Should().BeNull();
    }

    [Fact]
    public async Task Counts_UsersAndDevicesRights_CountsTheSeededRows()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.ServerInfo,
                MediaPermissionKeys.UsersManage,
                MediaPermissionKeys.DevicesManage
            ),
        };

        NMDataTable? table = await page.Counts();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["libraries"] = "2",
                    ["users"] = "2",
                    ["devices"] = "1",
                    ["inbox"] = "3",
                }
            );
    }

    [Fact]
    public async Task Counts_WithoutUsersOrDevicesRight_LeavesThoseRowsOut()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.ServerInfo
            ),
        };

        NMDataTable? table = await page.Counts();

        DashboardPages.Ids(table).Should().BeEquivalentTo("libraries", "inbox");
    }

    [Fact]
    public void Links_NoDiscDriveAndNoExtraRights_ListsOnlyTheOpenShortcuts()
    {
        Mock<IDriveMonitor> drives = new();
        drives.Setup(d => d.GetDrives()).Returns([]);
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            drives.Object
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerInfo),
        };

        NMDataTable? table = page.Links();

        string[] expected =
        [
            .. HomePageController
                .Shortcuts.Where(shortcut => shortcut.Right is null && !shortcut.NeedsDiscDrive)
                .Select(shortcut => shortcut.Key),
        ];
        DashboardPages.Ids(table).Should().BeEquivalentTo(expected);
        DashboardPages.Ids(table).Should().NotContain(["ripper", "users", "system"]);
    }

    [Fact]
    public void Links_DiscDriveAndSystemRight_AddsTheRipperAndSystemShortcuts()
    {
        Mock<IDriveMonitor> drives = new();
        drives
            .Setup(d => d.GetDrives())
            .Returns([new DiscDrive("/dev/sr0", "Disc", true, OpticalDiscType.Dvd)]);
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            drives.Object
        )
        {
            ControllerContext = DashboardPages.As(
                MediaPermissionKeys.ServerInfo,
                MediaPermissionKeys.ServerStatus
            ),
        };

        NMDataTable? table = page.Links();

        DashboardPages.Ids(table).Should().Contain(["ripper", "system"]);
        DashboardSlotReads.ById(table, "label")["system"].Should().Be("System");
    }

    [Fact]
    public async Task Recent_ActivityReadRight_ListsOnlyTheCallersOwnRowsNewestFirst()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.ActivityRead
            ),
        };

        List<NMActivityItem> items = [.. await page.Recent()];

        items.Select(item => item.Kind).Should().Equal("play-new", "play-old");
    }

    [Fact]
    public async Task Recent_NoActivityRight_ListsNothing()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(BudgetDatabase.Caller),
        };

        (await page.Recent()).Should().BeEmpty();
    }

    [Fact]
    public void Power_ServerPowerRight_OffersTheShutdownRequest()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerPower),
        };

        DashboardSlotReads
            .Strings(page.Power())
            .Should()
            .Contain("dashboard.server.shut_down")
            .And.Contain("/pages/dashboard/shutdown");
    }

    [Fact]
    public void Power_NoServerPowerRight_OffersNoButton()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(),
        };

        page.Power().Should().BeNull();
    }
}
