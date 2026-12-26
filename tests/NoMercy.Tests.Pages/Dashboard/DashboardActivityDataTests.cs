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
using NoMercy.Database.Models.Users;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Rune;
using NoMercy.Tests.Api.Dashboard;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardActivityDataTests
{
    private static readonly Ulid PhoneId = Ulid.NewUlid();
    private static readonly Ulid TabletId = Ulid.NewUlid();
    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static void Seed(MediaContext context)
    {
        context.Devices.AddRange(Device(PhoneId, "Phone"), Device(TabletId, "Tablet"));
        context.ActivityLogs.AddRange(
            DashboardSlotReads.Logged("phone-first", BudgetDatabase.Caller, 1, PhoneId),
            DashboardSlotReads.Logged("phone-second", BudgetDatabase.Caller, 4, PhoneId),
            DashboardSlotReads.Logged("tablet-only", BudgetDatabase.Caller, 7, TabletId)
        );
    }

    private static DeviceData Device(Ulid id, string name) =>
        new()
        {
            Id = id,
            DeviceId = "device-" + name,
            Name = name,
            Type = "web",
            Os = "Linux",
            Browser = "Firefox",
            Version = "1.0",
            Ip = "192.0.2.10",
            Fingerprint = "fp-" + name,
            CreatedAt = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc),
        };

    [Fact]
    public async Task Feed_NoFilter_ListsTheCallersRowsNewestFirst()
    {
        ActivityPageController page = new(DashboardSlotReads.FeedOf(Database), new(Database))
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.ActivityRead
            ),
        };

        List<NMActivityItem> items = (await page.Feed(null)).ItemsOf<NMActivityItem>();

        items
            .Select(item => item.Kind)
            .Should()
            .Equal("tablet-only", "phone-second", "phone-first");
    }

    [Fact]
    public async Task Feed_FilteredToOneDevice_ListsOnlyThatDevicesRows()
    {
        ActivityPageController page = new(DashboardSlotReads.FeedOf(Database), new(Database))
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.ActivityRead,
                MediaPermissionKeys.ServerWorkload
            ),
        };

        NMContainer part = await page.Feed(new() { DeviceId = PhoneId });
        List<NMActivityItem> items = part.ItemsOf<NMActivityItem>();

        items.Select(item => item.Kind).Should().Equal("phone-second", "phone-first");
    }

    [Fact]
    public async Task Activity_DeviceDetailWithDevicesRight_ListsThatDevicesRows()
    {
        DeviceDetailPageController page = new(
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDeviceOnline>(),
            Mock.Of<IDeviceWrites>()
        )
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.DevicesManage,
                MediaPermissionKeys.ServerWorkload
            ),
        };

        List<NMActivityItem> items = [.. await page.Activity(TabletId)];

        items.Select(item => item.Kind).Should().Equal("tablet-only");
    }

    [Fact]
    public async Task Activity_DeviceDetailWithoutDevicesRight_ListsNothing()
    {
        DeviceDetailPageController page = new(
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDeviceOnline>(),
            Mock.Of<IDeviceWrites>()
        )
        {
            ControllerContext = DashboardPages.As(BudgetDatabase.Caller),
        };

        (await page.Activity(TabletId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Device_NotificationDeviceKnownClientId_ReturnsThatDevicesRow()
    {
        Mock<IDeviceOnline> online = new();
        online.Setup(o => o.IsOnline(PhoneId)).Returns(true);
        NotificationDevicePageController page = new(
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            online.Object
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.DevicesManage),
        };

        NMDataTable? table = await page.Device("device-Phone");

        DashboardSlotReads
            .ById(table, "name")
            .Should()
            .Equal(new Dictionary<string, string> { [DeviceTable.Prefix + PhoneId] = "Phone" });
        DashboardSlotReads
            .ById(table, "online")
            .Should()
            .Equal(new Dictionary<string, string> { [DeviceTable.Prefix + PhoneId] = "true" });
        DashboardSlotReads
            .ById(table, "activity")
            .Should()
            .Equal(new Dictionary<string, string> { [DeviceTable.Prefix + PhoneId] = "2" });
    }

    [Fact]
    public async Task Device_NotificationDeviceUnknownClientId_ReturnsNoRows()
    {
        NotificationDevicePageController page = new(
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDeviceOnline>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.DevicesManage),
        };

        NMDataTable? table = await page.Device("device-ghost");

        DashboardPages.Ids(table).Should().BeEmpty();
    }

    [Fact]
    public async Task Activity_NotificationDeviceKnownClientId_ListsThatDevicesRows()
    {
        NotificationDevicePageController page = new(
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDeviceOnline>()
        )
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.DevicesManage,
                MediaPermissionKeys.ServerWorkload
            ),
        };

        List<NMActivityItem> items = [.. await page.Activity("device-Phone")];

        items.Select(item => item.Kind).Should().Equal("phone-second", "phone-first");
    }

    [Fact]
    public async Task Activity_NotificationDeviceUnknownClientId_ListsNothing()
    {
        NotificationDevicePageController page = new(
            new(Database),
            DashboardSlotReads.FeedOf(Database),
            Mock.Of<IDeviceOnline>()
        )
        {
            ControllerContext = DashboardPages.As(
                BudgetDatabase.Caller,
                MediaPermissionKeys.DevicesManage,
                MediaPermissionKeys.ServerWorkload
            ),
        };

        (await page.Activity("device-ghost")).Should().BeEmpty();
    }

    [Fact]
    public void Encoder_QueuePaused_OffersResume()
    {
        Mock<IEncoderQueueWrites> queue = new();
        queue.Setup(q => q.IsPaused()).Returns(true);
        JobsPageController page = new(null!, null!, queue.Object);

        List<string> strings = DashboardSlotReads.Strings(page.Encoder());

        strings
            .Should()
            .Contain("dashboard.jobs.resume_encoding")
            .And.Contain("/pages/dashboard/jobs/encoder/resume");
        strings
            .Should()
            .NotContain("dashboard.jobs.pause_encoding")
            .And.NotContain("/pages/dashboard/jobs/encoder/pause");
    }

    [Fact]
    public void Encoder_QueueRunning_OffersPause()
    {
        Mock<IEncoderQueueWrites> queue = new();
        queue.Setup(q => q.IsPaused()).Returns(false);
        JobsPageController page = new(null!, null!, queue.Object);

        List<string> strings = DashboardSlotReads.Strings(page.Encoder());

        strings
            .Should()
            .Contain("dashboard.jobs.pause_encoding")
            .And.Contain("/pages/dashboard/jobs/encoder/pause");
        strings
            .Should()
            .NotContain("dashboard.jobs.resume_encoding")
            .And.NotContain("/pages/dashboard/jobs/encoder/resume");
    }
}
