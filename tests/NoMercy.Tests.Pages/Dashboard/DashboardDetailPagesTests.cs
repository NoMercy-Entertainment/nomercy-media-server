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
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardDetailPagesTests
{
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-0000000000b2");
    private static readonly Ulid Films = Ulid.NewUlid();
    private static readonly Ulid Shows = Ulid.NewUlid();
    private static readonly Ulid FilmsFolder = Ulid.NewUlid();
    private static readonly Ulid ShowsFolder = Ulid.NewUlid();
    private static readonly Ulid PhoneId = Ulid.NewUlid();
    private static readonly Ulid TabletId = Ulid.NewUlid();
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static void Seed(MediaContext context)
    {
        Ulid driver = Ulid.NewUlid();

        context.Users.Add(
            new User
            {
                Id = Other,
                Name = "Ann",
                Email = "ann@example.test",
                Allowed = true,
            }
        );
        context.Libraries.AddRange(
            new Library
            {
                Id = Films,
                Title = "Films",
                Type = "movie",
                Order = 1,
            },
            new Library
            {
                Id = Shows,
                Title = "Shows",
                Type = "tv",
                Order = 2,
            }
        );
        context.LibraryUser.Add(new LibraryUser { LibraryId = Films, UserId = Other });
        context.Drivers.Add(
            new Driver
            {
                Id = driver,
                Name = "Disk",
                Type = "local",
            }
        );
        context.Folders.AddRange(
            new Folder
            {
                Id = FilmsFolder,
                Path = "/media/films",
                DriverId = driver,
            },
            new Folder
            {
                Id = ShowsFolder,
                Path = "/media/shows",
                DriverId = driver,
            }
        );
        context.FolderLibrary.AddRange(new(FilmsFolder, Films), new(ShowsFolder, Shows));
        context.Devices.AddRange(Device(PhoneId, "Phone"), Device(TabletId, "Tablet"));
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

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);

        return publisher;
    }

    private static UserPermissionsPageController Permissions(
        IUserWrites writes,
        params string[] rights
    ) =>
        new(new(Database), writes)
        {
            ControllerContext = DashboardPages.As(Publisher().Object, rights),
        };

    private static RowActionRequest Request(string id, string action) =>
        new() { RowId = id, Action = action };

    [Fact]
    public async Task Permissions_OtherUser_ListsEverySwitchAndEveryLibraryWithTheirState()
    {
        NMDataTable? table = await Permissions(
                Mock.Of<IUserWrites>(),
                MediaPermissionKeys.UsersPermissions
            )
            .Permissions(Other, null);

        DashboardPages
            .Column(table, "permission")
            .Should()
            .Contain(["Allowed", "Manager", "Films", "Shows"]);
        table!.Rows.Should().HaveCount(11);
    }

    [Fact]
    public async Task Permissions_NoRight_ReturnsNothing()
    {
        UserPermissionsPageController page = Permissions(
            Mock.Of<IUserWrites>(),
            MediaPermissionKeys.UsersManage
        );

        (await page.Permissions(Other, null)).Should().BeNull();
    }

    [Fact]
    public async Task Act_PermissionEnable_SetsThatPermissionForThatUser()
    {
        Mock<IUserWrites> writes = new();
        writes
            .Setup(value =>
                value.SetPermission(Other, It.IsAny<PermissionActor>(), "manage", true, Any)
            )
            .ReturnsAsync(PermissionOutcome.Changed);

        await Permissions(writes.Object, MediaPermissionKeys.UsersPermissions)
            .Act(Request("permission_" + Other + "|manage", "enable"));

        writes.Verify(
            value => value.SetPermission(Other, It.IsAny<PermissionActor>(), "manage", true, Any),
            Times.Once
        );
    }

    [Fact]
    public async Task Act_PermissionOnOwnAccount_ThrowsTheRefusal()
    {
        Mock<IUserWrites> writes = new();
        writes
            .Setup(value =>
                value.SetPermission(Other, It.IsAny<PermissionActor>(), "manage", true, Any)
            )
            .ReturnsAsync(PermissionOutcome.NotYours);

        Func<Task> act = () =>
            Permissions(writes.Object, MediaPermissionKeys.UsersPermissions)
                .Act(Request("permission_" + Other + "|manage", "enable"));

        await act.Should().ThrowAsync<ServerError>();
    }

    [Fact]
    public async Task Folders_OneLibrary_ListsItsFolderAndNotTheOtherLibrarys()
    {
        LibraryFoldersPageController page = new(
            new(Database),
            Mock.Of<ILibraryFormWrites>(),
            Mock.Of<ILibraryContentWrites>(),
            Mock.Of<IDriverWrites>(),
            Mock.Of<ILibraryFolderAvailability>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.LibraryManage),
        };

        NMDataTable? table = await page.Folders(Films, null);

        DashboardPages.Column(table, "path").Should().Equal("/media/films");
    }

    [Fact]
    public async Task Act_RemoveFolder_RemovesThatFolderFromThatLibrary()
    {
        Mock<ILibraryFormWrites> writes = new();
        writes
            .Setup(value => value.RemoveFolder(Films, FilmsFolder, Any))
            .ReturnsAsync(WriteResult<string>.Done("Films", "ok"));
        LibraryFoldersPageController page = new(
            new(Database),
            writes.Object,
            Mock.Of<ILibraryContentWrites>(),
            Mock.Of<IDriverWrites>(),
            Mock.Of<ILibraryFolderAvailability>()
        )
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.LibraryManage
            ),
        };

        await page.Act(Request("folder_" + Films + "|" + FilmsFolder, "remove-folder"));

        writes.Verify(value => value.RemoveFolder(Films, FilmsFolder, Any), Times.Once);
    }

    [Fact]
    public async Task Device_OneId_ListsOnlyThatDeviceWithRemove()
    {
        DeviceDetailPageController page = new(
            new(Database),
            null!,
            Mock.Of<IDeviceOnline>(),
            Mock.Of<IDeviceWrites>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.DevicesManage),
        };

        NMDataTable? table = await page.Device(TabletId);

        DashboardPages.Ids(table).Should().Equal("device_" + TabletId);
        table!.Rows![0].Actions.Should().Equal(DeviceDetailPageController.Remove);
    }

    [Fact]
    public async Task Act_DeviceRemove_RemovesThatDevice()
    {
        Mock<IDeviceWrites> writes = new();
        writes
            .Setup(value => value.RemoveOne(It.IsAny<Ulid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        DeviceDetailPageController page = new(
            new(Database),
            null!,
            Mock.Of<IDeviceOnline>(),
            writes.Object
        )
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.DevicesManage
            ),
        };

        await page.Act(Request("device_" + PhoneId, DeviceDetailPageController.Remove));

        writes.Verify(value => value.RemoveOne(PhoneId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Send_NoUserChosen_BroadcastsToEveryone()
    {
        Mock<INotificationWrites> writes = new();
        writes
            .Setup(value => value.Broadcast(It.IsAny<NewNotification>(), Any))
            .ReturnsAsync(
                WriteResult<NotificationSent>.Done(
                    new("T", "B", "info", 2, null),
                    "Notification sent"
                )
            );
        NotificationsPageController page = new(new(Database), writes.Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.NotificationsSend),
        };

        WriteAnswer answer = await page.Send(new() { Title = "T", Body = "B" });

        answer.Message!.Key.Should().Be("Notification sent");
        writes.Verify(value => value.Send(It.IsAny<NewNotification>(), Any), Times.Never);
    }

    [Fact]
    public async Task Send_RefusedWrite_ThrowsTheRefusal()
    {
        Mock<INotificationWrites> writes = new();
        writes
            .Setup(value => value.Broadcast(It.IsAny<NewNotification>(), Any))
            .ReturnsAsync(
                WriteResult<NotificationSent>.Refused(WriteStatus.BadRequest, "title is required.")
            );
        NotificationsPageController page = new(new(Database), writes.Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.NotificationsSend),
        };

        Func<Task> act = () => page.Send(new() { Title = "", Body = "B" });

        await act.Should().ThrowAsync<ServerError>();
    }
}
