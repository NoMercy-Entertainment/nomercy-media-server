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
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class RowActionsTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);
    private static readonly Ulid LibraryId = Ulid.NewUlid();
    private static readonly Ulid PlainPluginId = Ulid.NewUlid();
    private static readonly Ulid PendingPluginId = Ulid.NewUlid();
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();
    private static readonly string DeviceChange = typeof(DeviceData).Name;

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static void Seed(MediaContext context)
    {
        context.Users.Add(
            new User
            {
                Id = DashboardPages.Caller,
                Name = "Zed",
                Email = "zed@example.test",
                Allowed = true,
                Manage = true,
            }
        );
        context.Libraries.Add(
            new Library
            {
                Id = LibraryId,
                Title = "Films",
                Type = "movie",
                Order = 1,
            }
        );
        context.LibraryUser.Add(
            new LibraryUser { LibraryId = LibraryId, UserId = DashboardPages.Caller }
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
                Fingerprint = "fp-1",
                CreatedAt = Now,
            }
        );
        context.InboxItems.Add(
            new InboxItem
            {
                Id = Ulid.NewUlid(),
                SourcePath = "/drop/a.mkv",
                Status = "NeedsReview",
                CreatedAt = Now,
            }
        );
        context.Specials.Add(
            new Special
            {
                Id = Ulid.NewUlid(),
                Title = "Alpha",
                TitleSort = "Alpha",
                Order = 1,
            }
        );
        context.IncompleteEncodes.Add(
            new IncompleteEncode
            {
                MediaId = 11,
                FolderId = "folder-a",
                Title = "Alpha",
                MissingRenditions = "720p",
                AttemptsMade = 1,
                FirstSeenAt = Now,
                LastSeenAt = Now,
            }
        );
    }

    private sealed class Offline : IDeviceOnline
    {
        public bool IsOnline(Ulid deviceId) => false;
    }

    private static PluginInfo PluginOf(Ulid id, string name, string? approvalReason) =>
        new()
        {
            Id = id,
            Name = name,
            Description = "made up",
            Version = new Version(1, 0, 0),
            Status = PluginStatus.Active,
            Trusted = true,
            ApprovalReason = approvalReason,
        };

    private static Mock<IPluginManager> PluginManager()
    {
        Mock<IPluginManager> manager = new();
        manager
            .Setup(value => value.GetInstalledPlugins())
            .Returns([
                PluginOf(PlainPluginId, "Alpha", null),
                PluginOf(PendingPluginId, "Beta", "new permissions"),
            ]);

        return manager;
    }

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);

        return publisher;
    }

    private static RowActionRequest Request(string prefix, object key, string action) =>
        new() { RowId = prefix + key, Action = action };

    private static string[] KeysOf(NMDataTable? table, int row = 0) =>
        [.. table!.Rows![row].Actions ?? []];

    [Fact]
    public async Task Devices_Manager_RowsCarryRemoveOneAndClearLogs()
    {
        DevicesPageController page = new(new(Database), new Offline(), Mock.Of<IDeviceWrites>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.DevicesManage),
        };

        KeysOf(await page.Devices(null)).Should().Equal("remove-one", "clear-logs");
        KeysOf(await page.Offline(null)).Should().Equal("remove-one", "remove-offline");
    }

    [Fact]
    public async Task Devices_PlainUser_GetsNoRowsAndNoActions()
    {
        DevicesPageController page = new(new(Database), new Offline(), Mock.Of<IDeviceWrites>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.UsersManage),
        };

        (await page.Devices(null)).Should().BeNull();
    }

    [Fact]
    public async Task Inbox_Manager_RowsCarryDismiss()
    {
        InboxPageController page = new(
            new(Database),
            DashboardPages.Settings(),
            Mock.Of<IInboxWrites>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.LibraryManage),
        };

        KeysOf(await page.Items(null)).Should().Equal("dismiss", "assign");
    }

    [Fact]
    public async Task Libraries_Manager_RowsCarryRescanRefreshAndScanNew()
    {
        LibrariesPageController page = new(
            new(Database),
            Mock.Of<ILibraryWrites>(),
            Mock.Of<ILibraryFormWrites>(),
            Mock.Of<IDriverWrites>(),
            new(Database)
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.LibraryManage),
        };

        KeysOf(await page.Libraries(null)).Should().Equal("rescan", "refresh", "scan-new", "sort");
    }

    [Fact]
    public async Task Specials_Manager_RowsCarryRescanAndDelete()
    {
        SpecialsPageController page = new(new(Database), Mock.Of<ISpecialWrites>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.SpecialsManage),
        };

        KeysOf(await page.Specials(null)).Should().BeEquivalentTo(["rescan", "delete", "sort"]);
    }

    [Fact]
    public async Task Plugins_Manager_ApprovedPluginCarriesBothAndPendingPluginOnlyDisable()
    {
        PluginsPageController page = new(PluginManager().Object, Mock.Of<IPluginWrites>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.PluginsManage),
        };

        NMDataTable? table = await page.Plugins(null);

        KeysOf(table, 0).Should().Equal("enable", "disable", "consent");
        KeysOf(table, 1).Should().Equal("disable");
    }

    [Fact]
    public async Task Incomplete_TasksManager_RowsCarryDelete()
    {
        IncompleteEncodesPageController page = new(
            new(Database),
            DashboardPages.Settings(),
            Mock.Of<IIncompleteEncodeWrites>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.TasksManage),
        };

        KeysOf(await page.Incomplete(null)).Should().Equal("delete", "retry");
    }

    [Fact]
    public async Task Act_DeviceRemoveOne_RunsTheWriteAndTellsEveryoneTheDeviceChanged()
    {
        Ulid device = Ulid.NewUlid();
        Mock<IDeviceWrites> writes = new();
        writes.Setup(value => value.RemoveOne(device, Any)).ReturnsAsync(true);
        Mock<IChangePublisher> publisher = Publisher();
        DevicesPageController page = new(new(Database), new Offline(), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.DevicesManage
            ),
        };

        WriteAnswer answer = await page.Act(Request("device_", device, "remove-one"));

        writes.Verify(value => value.RemoveOne(device, Any), Times.Once);
        answer.Change!.Changed.Should().Contain(DeviceChange);
        publisher.Verify(value =>
            value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(DeviceChange)))
        );
    }

    [Fact]
    public async Task Act_DeviceRemoveOffline_RunsTheWrite()
    {
        Mock<IDeviceWrites> writes = new();
        DevicesPageController page = new(new(Database), new Offline(), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.DevicesManage
            ),
        };

        await page.Act(Request("device_", "all", "remove-offline"));

        writes.Verify(value => value.RemoveOffline(Any), Times.Once);
    }

    [Fact]
    public async Task Act_DeviceClearLogs_RunsTheWrite()
    {
        Mock<IDeviceWrites> writes = new();
        DevicesPageController page = new(new(Database), new Offline(), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.DevicesManage
            ),
        };

        await page.Act(Request("device_", "all", "clear-logs"));

        writes.Verify(value => value.ClearLogs(Any), Times.Once);
    }

    [Fact]
    public async Task Act_InboxDismiss_RunsTheWriteAndTellsEveryone()
    {
        Ulid item = Ulid.NewUlid();
        Mock<IInboxWrites> writes = new();
        writes.Setup(value => value.Dismiss(item, Any)).ReturnsAsync(true);
        Mock<IChangePublisher> publisher = Publisher();
        InboxPageController page = new(new(Database), DashboardPages.Settings(), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.LibraryManage
            ),
        };

        await page.Act(Request("inbox_", item, "dismiss"));

        writes.Verify(value => value.Dismiss(item, Any), Times.Once);
        publisher.Verify(value =>
            value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(InboxItem))))
        );
    }

    [Theory]
    [InlineData("rescan")]
    [InlineData("refresh")]
    [InlineData("scan-new")]
    public async Task Act_LibraryAction_RunsTheMatchingWrite(string action)
    {
        Mock<ILibraryWrites> writes = new();
        writes.Setup(value => value.Rescan(LibraryId, Any)).ReturnsAsync(true);
        writes.Setup(value => value.Refresh(LibraryId, Any)).ReturnsAsync(true);
        writes.Setup(value => value.ScanNew(LibraryId, Any)).ReturnsAsync(true);
        Mock<IChangePublisher> publisher = Publisher();
        LibrariesPageController page = new(
            new(Database),
            writes.Object,
            Mock.Of<ILibraryFormWrites>(),
            Mock.Of<IDriverWrites>(),
            new(Database)
        )
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.LibraryManage
            ),
        };

        await page.Act(Request("library_", LibraryId, action));

        writes
            .Invocations.Select(call => call.Method.Name)
            .Should()
            .Equal(ExpectedLibraryWrite(action));
        publisher.Verify(value =>
            value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(Library))))
        );
    }

    private static string ExpectedLibraryWrite(string action) =>
        action switch
        {
            "rescan" => nameof(ILibraryWrites.Rescan),
            "refresh" => nameof(ILibraryWrites.Refresh),
            _ => nameof(ILibraryWrites.ScanNew),
        };

    [Fact]
    public async Task Act_SpecialDelete_RunsTheWriteAndTellsEveryoneTheSpecialsChanged()
    {
        Ulid special = Ulid.NewUlid();
        Mock<ISpecialWrites> writes = new();
        writes.Setup(value => value.Delete(special, Any)).ReturnsAsync(true);
        Mock<IChangePublisher> publisher = Publisher();
        SpecialsPageController page = new(new(Database), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.SpecialsManage
            ),
        };

        await page.Act(Request("special_", special, "delete"));

        writes.Verify(value => value.Delete(special, Any), Times.Once);
        publisher.Verify(value =>
            value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(Special))))
        );
    }

    [Fact]
    public async Task Act_SpecialRescan_RunsTheWrite()
    {
        Ulid special = Ulid.NewUlid();
        Mock<ISpecialWrites> writes = new();
        writes.Setup(value => value.Rescan(special, Any)).ReturnsAsync(true);
        SpecialsPageController page = new(new(Database), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.SpecialsManage
            ),
        };

        await page.Act(Request("special_", special, "rescan"));

        writes.Verify(value => value.Rescan(special, Any), Times.Once);
    }

    [Fact]
    public async Task Act_PluginDisable_RunsTheManagerAndTellsEveryone()
    {
        Mock<IPluginManager> manager = PluginManager();
        Mock<IChangePublisher> publisher = Publisher();
        PluginsPageController page = new(manager.Object, Mock.Of<IPluginWrites>())
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.PluginsManage
            ),
        };

        await page.Act(Request("plugin_", PlainPluginId, "disable"));

        manager.Verify(value => value.DisablePluginAsync(PlainPluginId, Any), Times.Once);
        publisher.Verify(value =>
            value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(PluginInfo))))
        );
    }

    [Fact]
    public async Task Act_PluginEnableOfAnApprovedPlugin_RunsTheManager()
    {
        Mock<IPluginManager> manager = PluginManager();
        PluginsPageController page = new(manager.Object, Mock.Of<IPluginWrites>())
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.PluginsManage
            ),
        };

        await page.Act(Request("plugin_", PlainPluginId, "enable"));

        manager.Verify(value => value.EnablePluginAsync(PlainPluginId, Any), Times.Once);
    }

    [Fact]
    public async Task Act_PluginEnableWhileAwaitingApproval_RefusesAndEnablesNothing()
    {
        Mock<IPluginManager> manager = PluginManager();
        PluginsPageController page = new(manager.Object, Mock.Of<IPluginWrites>())
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.PluginsManage
            ),
        };

        Func<Task> enable = () => page.Act(Request("plugin_", PendingPluginId, "enable"));

        (await enable.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Request.Invalid);
        manager.Verify(value => value.EnablePluginAsync(It.IsAny<Ulid>(), Any), Times.Never);
    }

    [Fact]
    public async Task Act_IncompleteEncodeDelete_RunsTheWriteAndTellsEveryone()
    {
        Mock<IIncompleteEncodeWrites> writes = new();
        writes.Setup(value => value.Delete(7, Any)).ReturnsAsync(true);
        Mock<IChangePublisher> publisher = Publisher();
        IncompleteEncodesPageController page = new(
            new(Database),
            DashboardPages.Settings(),
            writes.Object
        )
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.TasksManage
            ),
        };

        await page.Act(Request("incomplete_", 7, "delete"));

        writes.Verify(value => value.Delete(7, Any), Times.Once);
        publisher.Verify(value =>
            value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(IncompleteEncode))))
        );
    }

    [Fact]
    public async Task Act_CallerWithoutTheRight_IsForbiddenAndNothingRuns()
    {
        Mock<IDeviceWrites> writes = new();
        DevicesPageController page = new(new(Database), new Offline(), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.UsersManage
            ),
        };

        Func<Task> act = () => page.Act(Request("device_", Ulid.NewUlid(), "remove-one"));

        (await act.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Auth.Forbidden);
        writes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Act_UnknownActionOrWrongRowPrefix_IsInvalid()
    {
        DevicesPageController page = new(new(Database), new Offline(), Mock.Of<IDeviceWrites>())
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.DevicesManage
            ),
        };

        Func<Task> unknown = () => page.Act(Request("device_", Ulid.NewUlid(), "explode"));
        Func<Task> wrongRow = () => page.Act(Request("inbox_", Ulid.NewUlid(), "remove-one"));

        (await unknown.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Request.Invalid);
        (await wrongRow.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Request.Invalid);
    }

    [Fact]
    public async Task Act_WriteFindsNothing_AnswersNotFoundAndTellsNoOne()
    {
        Mock<IChangePublisher> publisher = Publisher();
        Mock<IInboxWrites> writes = new();
        writes.Setup(value => value.Dismiss(It.IsAny<Ulid>(), Any)).ReturnsAsync(false);
        InboxPageController page = new(new(Database), DashboardPages.Settings(), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.LibraryManage
            ),
        };

        Func<Task> act = () => page.Act(Request("inbox_", Ulid.NewUlid(), "dismiss"));

        (await act.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Content.NotFound);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Never);
    }
}
