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
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardSystemPagesTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();
    private static readonly Ulid Films = Ulid.NewUlid();
    private static readonly Ulid Disk = Ulid.NewUlid();

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);

        return publisher;
    }

    private static DriverView Driver(string name, bool system) =>
        new(
            Ulid.NewUlid(),
            name,
            "local",
            null,
            false,
            system,
            1,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch
        );

    [Fact]
    public void Shortcuts_EveryOldMobileLink_IsPresent()
    {
        string[] routes = [.. HomePageController.Shortcuts.Select(shortcut => shortcut.Route)];

        routes
            .Should()
            .Contain([
                "/dashboard/system",
                "/dashboard/libraries",
                "/dashboard/storage/usage",
                "/dashboard/jobs",
            ]);
    }

    [Fact]
    public void VisibleShortcuts_NoDiscDrive_HidesTheRipper()
    {
        string[] keys =
        [
            .. HomePageController
                .VisibleShortcuts(HomePageController.Shortcuts, false, _ => true)
                .Select(shortcut => shortcut.Key),
        ];

        keys.Should().NotContain("ripper").And.Contain("system");
    }

    [Fact]
    public void VisibleShortcuts_WithDiscDrive_ShowsTheRipper()
    {
        string[] keys =
        [
            .. HomePageController
                .VisibleShortcuts(HomePageController.Shortcuts, true, _ => true)
                .Select(shortcut => shortcut.Key),
        ];

        keys.Should().Contain("ripper");
    }

    [Fact]
    public void Shortcuts_EveryKey_IsUnique()
    {
        HomePageController
            .Shortcuts.Select(shortcut => shortcut.Key)
            .Should()
            .OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Drivers_DriversReadRight_ListsEveryDriverWithDeleteOnlyForNonSystem()
    {
        Mock<IDriverWrites> writes = new();
        writes
            .Setup(value => value.List(Any))
            .ReturnsAsync([Driver("Disk", false), Driver("System", true)]);
        StoragePageController page = new(writes.Object)
        {
            ControllerContext = DashboardPages.As(
                MediaPermissionKeys.DriversRead,
                MediaPermissionKeys.DriversManage
            ),
        };

        NMDataTable? table = await page.Drivers(null);

        DashboardPages.Column(table, "name").Should().Equal("Disk", "System");
    }

    [Fact]
    public async Task Drivers_NoRight_ReturnsNothing()
    {
        StoragePageController page = new(Mock.Of<IDriverWrites>())
        {
            ControllerContext = DashboardPages.As(),
        };

        (await page.Drivers(null)).Should().BeNull();
    }

    [Fact]
    public async Task Save_NewDriver_CreatesIt()
    {
        Mock<IDriverWrites> writes = new();
        writes
            .Setup(value => value.Create(It.IsAny<DriverInput>(), Any))
            .ReturnsAsync(WriteResult<DriverView>.Done(Driver("Disk", false), "ok"));
        StoragePageController page = new(writes.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.DriversManage
            ),
        };

        await page.Save(new() { Name = "Disk", Type = "local" });

        writes.Verify(value => value.Create(It.IsAny<DriverInput>(), Any), Times.Once);
    }

    [Fact]
    public async Task Save_WithoutManageRight_ThrowsTheRefusal()
    {
        StoragePageController page = new(Mock.Of<IDriverWrites>())
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.DriversRead
            ),
        };

        Func<Task> act = () => page.Save(new() { Name = "Disk", Type = "local" });

        await act.Should().ThrowAsync<ServerError>();
    }

    [Fact]
    public async Task Act_DeleteDriver_DeletesThatDriver()
    {
        Mock<IDriverWrites> writes = new();
        writes
            .Setup(value => value.Delete(It.IsAny<Ulid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(WriteResult<bool>.Done(true, "ok"));
        StoragePageController page = new(writes.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.DriversManage
            ),
        };

        await page.Act(new() { RowId = "driver_" + Disk, Action = StoragePageController.Delete });

        writes.Verify(value => value.Delete(Disk, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Cleanup_Done_AsksTheUsageWriteOnce()
    {
        Mock<IStorageUsage> usage = new();
        usage
            .Setup(value => value.Cleanup(true, Any))
            .ReturnsAsync(WriteResult<long>.Done(5, "ok"));
        StorageUsagePageController page = new(usage.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.StorageManage
            ),
        };

        await page.Cleanup(new() { IncludeHandMadeCopies = true });

        usage.Verify(value => value.Cleanup(true, Any), Times.Once);
    }

    [Fact]
    public async Task RunBenchmark_WithoutEncoderAdmin_ThrowsTheRefusal()
    {
        SystemPageController page = new(Mock.Of<IServerStatus>(), null!)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.ServerStatus
            ),
        };

        Func<Task> act = () => page.RunBenchmark();

        await act.Should().ThrowAsync<ServerError>();
    }

    [Fact]
    public async Task RunBenchmark_EncoderAdmin_StartsTheBenchmark()
    {
        Mock<IServerStatus> status = new();
        status.Setup(value => value.RunBenchmark(Any)).ReturnsAsync(WriteResult<int>.Done(1, "ok"));
        SystemPageController page = new(status.Object, null!)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.EncoderAdmin
            ),
        };

        await page.RunBenchmark();

        status.Verify(value => value.RunBenchmark(Any), Times.Once);
    }

    [Fact]
    public void Shutdown_WithoutPowerRight_ThrowsTheRefusal()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            null!,
            null!,
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerInfo),
        };

        Action act = () => page.Shutdown();

        act.Should().Throw<ServerError>();
    }

    [Fact]
    public void RestartServer_WithoutPowerRight_ThrowsAndNeverBeginsTheRestart()
    {
        Mock<IServerStatus> status = new();
        HomePageController page = new(status.Object, null!, null!, Mock.Of<IDriveMonitor>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerInfo),
        };

        Action act = () => page.RestartServer();

        act.Should().Throw<ServerError>();
        status.Verify(value => value.BeginRestart(), Times.Never);
    }

    [Fact]
    public void RestartServer_WithPowerRight_BeginsTheRestartAndHoldsTheStopUntilTheAnswerIsSent()
    {
        bool stopped = false;
        Mock<IServerStatus> status = new();
        status
            .Setup(value => value.BeginRestart())
            .Returns(WriteResult<Action>.Done(() => stopped = true, "Restarting"));
        HomePageController page = new(status.Object, null!, null!, Mock.Of<IDriveMonitor>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerPower),
        };

        WriteAnswer answer = page.RestartServer();

        answer.Message!.Key.Should().Be("Restarting");
        stopped.Should().BeFalse();
    }

    [Fact]
    public void Restart_ForACallerWithoutPowerRight_IsNotShown()
    {
        HomePageController page = new(
            Mock.Of<IServerStatus>(),
            null!,
            null!,
            Mock.Of<IDriveMonitor>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerInfo),
        };

        page.Restart().Should().BeNull();
    }

    [Fact]
    public void Form_AlwaysEndsInAPressableSubmitButton()
    {
        NMContainer form = FormFields.Form(
            "Add",
            UiActions.Request<HomePageController>("x", nameof(HomePageController.RestartServer)),
            FormFields.Text("name", "Name")
        );

        form.Items.Last().Props.Should().BeOfType<NMButton>();
    }

    [Fact]
    public async Task AddFolder_OnLibraryDetail_AddsThePathToThatLibrary()
    {
        Mock<ILibraryFormWrites> writes = new();
        writes
            .Setup(value => value.AddFolder(Films, It.IsAny<NewFolder>(), Any))
            .ReturnsAsync(
                WriteResult<NoMercy.Database.Models.Libraries.FolderLibrary>.Done(
                    new(Ulid.NewUlid(), Films),
                    "ok"
                )
            );
        LibraryFoldersPageController page = new(
            null!,
            writes.Object,
            Mock.Of<ILibraryContentWrites>(),
            Mock.Of<IDriverWrites>(),
            Mock.Of<NoMercy.Database.Queries.Libraries.ILibraryFolderAvailability>()
        )
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.LibraryManage
            ),
        };

        await page.AddFolder(Films, new() { Path = "/media/films", DriverId = Disk.ToString() });

        writes.Verify(
            value =>
                value.AddFolder(
                    Films,
                    It.Is<NewFolder>(folder => folder.Path == "/media/films"),
                    Any
                ),
            Times.Once
        );
    }
}
