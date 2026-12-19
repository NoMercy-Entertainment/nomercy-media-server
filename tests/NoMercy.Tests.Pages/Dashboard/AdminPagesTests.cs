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
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Devices;
using NoMercy.Database.Queries.Inbox;
using NoMercy.Database.Queries.Users;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Events;
using NoMercy.Events.Inbox;
using NoMercy.Events.Media;
using NoMercy.Events.Playback;
using NoMercy.Events.Plugins;
using NoMercy.Events.Users;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Dto;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Changes;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Pages.Dashboard.Logs;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class AdminPagesTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-0000000000b2");
    private static readonly Ulid LibraryA = Ulid.NewUlid();
    private static readonly Ulid LibraryB = Ulid.NewUlid();
    private static readonly Ulid OnlineDevice = Ulid.NewUlid();
    private static readonly Ulid IdleDevice = Ulid.NewUlid();

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private sealed class FixedOnline(params Ulid[] online) : IDeviceOnline
    {
        public bool IsOnline(Ulid deviceId) => online.Contains(deviceId);
    }

    private static NoMercy.Database.Models.Users.Device DeviceOf(
        Ulid id,
        string name,
        string? fingerprint
    ) =>
        new()
        {
            Id = id,
            DeviceId = $"device-{name}",
            Name = name,
            Type = "web",
            Os = "Linux",
            Browser = "Firefox",
            Version = "1.0",
            Ip = "192.0.2.10",
            Fingerprint = fingerprint,
            CreatedAt = Now,
        };

    private static void Seed(MediaContext context)
    {
        context.Users.AddRange(
            new User
            {
                Id = DashboardPages.Caller,
                Name = "Zed",
                Email = "zed@example.test",
                Allowed = true,
                Manage = true,
            },
            new User
            {
                Id = Other,
                Name = "Amy",
                Email = "amy@example.test",
                Allowed = true,
            }
        );
        context.Libraries.AddRange(
            new Library
            {
                Id = LibraryA,
                Title = "Films",
                Type = "movie",
                Order = 2,
                AutoRefreshInterval = 12,
            },
            new Library
            {
                Id = LibraryB,
                Title = "Anime",
                Type = "tv",
                Order = 1,
            }
        );
        context.LibraryUser.AddRange(
            new LibraryUser { LibraryId = LibraryA, UserId = DashboardPages.Caller },
            new LibraryUser { LibraryId = LibraryB, UserId = DashboardPages.Caller },
            new LibraryUser { LibraryId = LibraryB, UserId = Other }
        );
        context.Devices.AddRange(
            DeviceOf(OnlineDevice, "Phone", "fp-1"),
            DeviceOf(IdleDevice, "Laptop", "fp-2"),
            DeviceOf(Ulid.NewUlid(), "Unpaired", null)
        );
        context.InboxItems.AddRange(
            new InboxItem
            {
                Id = Ulid.NewUlid(),
                SourcePath = "/drop/a.mkv",
                Status = "NeedsReview",
                CreatedAt = Now.AddHours(-2),
            },
            new InboxItem
            {
                Id = Ulid.NewUlid(),
                SourcePath = "/drop/b.mkv",
                Status = "Dismissed",
                CreatedAt = Now.AddHours(-1),
            }
        );
        context.Specials.AddRange(
            new Special
            {
                Id = Ulid.NewUlid(),
                Title = "Beta",
                TitleSort = "Beta",
                Order = 2,
            },
            new Special
            {
                Id = Ulid.NewUlid(),
                Title = "Alpha",
                TitleSort = "Alpha",
                Order = 1,
                Creator = "zed",
            }
        );
    }

    private static DevicesPageController Devices(params string[] rights) =>
        new(new(Database), new FixedOnline(OnlineDevice), Mock.Of<IDeviceWrites>())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Devices_Manager_ListsTheRowsOfTheOldEndpointWithOnlineAsAFlag()
    {
        List<NoMercy.Database.Models.Users.Device> old = await new DeviceQueries(
            Database
        ).GetListedDevices();

        NMDataTable? table = await Devices(MediaPermissionKeys.DevicesManage).Devices(null);

        DashboardPages
            .Ids(table)
            .Should()
            .BeEquivalentTo(old.Select(device => $"device_{device.Id}"));
        DashboardPages.Column(table, "name").Should().Equal("Laptop", "Phone");
        DashboardPages.Column(table, "online").Should().Equal(Raw.Flag(false), Raw.Flag(true));
    }

    [Fact]
    public async Task Offline_Manager_ListsEveryDeviceWithoutAConnectionTheOldRemoveOfflineTakes()
    {
        NMDataTable? table = await Devices(MediaPermissionKeys.DevicesManage).Offline(null);

        DashboardPages.Column(table, "name").Should().Equal("Laptop", "Unpaired");
    }

    [Fact]
    public async Task Devices_SortByNameDescending_OrdersByText()
    {
        NMDataTable? table = await Devices(MediaPermissionKeys.DevicesManage)
            .Devices(new() { Key = "name", Descending = true });

        DashboardPages.Column(table, "name").Should().Equal("Phone", "Laptop");
    }

    [Fact]
    public async Task Devices_CallerWithoutTheDevicesRight_GetsNoData()
    {
        (await Devices(MediaPermissionKeys.UsersManage).Devices(null)).Should().BeNull();
        (await Devices(MediaPermissionKeys.UsersManage).Offline(null)).Should().BeNull();
    }

    private static UsersPageController Users(params string[] rights) =>
        new(new(Database), Mock.Of<IUserWrites>())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Users_Manager_ListsTheUsersOfTheOldEndpointWithTheirLibraryCount()
    {
        List<User> old = await new UserQueries(Database).GetAllWithLibrariesAsync();

        NMDataTable? table = await Users(MediaPermissionKeys.UsersManage).Users(null);

        DashboardPages.Ids(table).Should().BeEquivalentTo(old.Select(user => $"user_{user.Id}"));
        DashboardPages.Column(table, "name").Should().Equal("Amy", "Made Up", "Zed");
        DashboardPages.Column(table, "libraries").Should().Equal("1", "2", "2");
        DashboardPages.Column(table, "manage").Should().Contain(Raw.Flag(true));
    }

    [Fact]
    public async Task Users_SortByLibrariesDescending_OrdersByNumber()
    {
        NMDataTable? table = await Users(MediaPermissionKeys.UsersManage)
            .Users(new() { Key = "libraries", Descending = false });

        DashboardPages.Column(table, "name").First().Should().Be("Amy");
    }

    [Fact]
    public async Task Users_CallerWithoutTheUsersRight_GetsNoData()
    {
        (await Users(MediaPermissionKeys.DevicesManage).Users(null)).Should().BeNull();
    }

    private static InboxPageController Inbox(params string[] rights) =>
        new(new(Database), DashboardPages.Settings(), Mock.Of<IInboxWrites>())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Inbox_Manager_ListsTheItemsOfTheOldEndpointNewestFirst()
    {
        List<InboxItem> old = await new InboxQueries(Database).GetAllAsync(null);

        NMDataTable? table = await Inbox(MediaPermissionKeys.LibraryManage).Items(null);

        DashboardPages.Ids(table).Should().Equal(old.Select(item => $"inbox_{item.Id}"));
        DashboardPages.Column(table, "source").Should().Equal(old.Select(item => item.SourcePath));
    }

    [Fact]
    public async Task Inbox_FilteredByStatus_KeepsTheItemsTheOldFilterKeeps()
    {
        NMDataTable? table = await Inbox(MediaPermissionKeys.LibraryManage)
            .Items(new() { Status = "NeedsReview" });

        DashboardPages.Column(table, "source").Should().Equal("/drop/a.mkv");
    }

    [Fact]
    public async Task Inbox_SortBySourceAscending_OrdersByText()
    {
        NMDataTable? table = await Inbox(MediaPermissionKeys.LibraryManage)
            .Items(new() { Key = "source", Descending = false });

        DashboardPages.Column(table, "source").Should().Equal("/drop/a.mkv", "/drop/b.mkv");
    }

    [Fact]
    public async Task Inbox_CallerWithoutTheLibraryRight_GetsNoData()
    {
        (await Inbox(MediaPermissionKeys.DevicesManage).Items(null)).Should().BeNull();
    }

    private static LibrariesPageController Libraries(Guid user, params string[] rights) =>
        new(
            new(Database),
            Mock.Of<ILibraryWrites>(),
            Mock.Of<ILibraryFormWrites>(),
            Mock.Of<IDriverWrites>(),
            new(Database)
        )
        {
            ControllerContext = DashboardPages.As(user, rights),
        };

    [Fact]
    public async Task Libraries_Manager_ListsTheLibrariesOfTheCallerLikeTheOldEndpoint()
    {
        List<Library> old = await new LibraryRepository(Database).GetDashboardLibraries(
            DashboardPages.Caller
        );

        NMDataTable? table = await Libraries(
                DashboardPages.Caller,
                MediaPermissionKeys.LibraryManage
            )
            .Libraries(null);

        DashboardPages
            .Ids(table)
            .Should()
            .BeEquivalentTo(old.Select(library => $"library_{library.Id}"));
        DashboardPages.Column(table, "title").Should().Equal("Anime", "Films");
        DashboardPages.Column(table, "refresh").Should().Equal("0", "12");
    }

    [Fact]
    public async Task Libraries_OtherUser_SeesOnlyTheirOwnLibraries()
    {
        NMDataTable? table = await Libraries(Other, MediaPermissionKeys.LibraryManage)
            .Libraries(null);

        DashboardPages.Column(table, "title").Should().Equal("Anime");
    }

    [Fact]
    public async Task Libraries_SortByRefreshDescending_OrdersByNumber()
    {
        NMDataTable? table = await Libraries(
                DashboardPages.Caller,
                MediaPermissionKeys.LibraryManage
            )
            .Libraries(new() { Key = "refresh", Descending = true });

        DashboardPages.Column(table, "title").Should().Equal("Films", "Anime");
    }

    [Fact]
    public async Task Libraries_CallerWithoutTheLibraryRight_GetsNoData()
    {
        (await Libraries(DashboardPages.Caller, MediaPermissionKeys.DevicesManage).Libraries(null))
            .Should()
            .BeNull();
    }

    private static SpecialsPageController Specials(params string[] rights) =>
        new(new(Database), Mock.Of<ISpecialWrites>())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Specials_Manager_ListsTheSpecialsOfTheOldEndpointInItsOrder()
    {
        List<Special> old = await new SpecialRepository(
            Database.CreateDbContext(),
            Database
        ).GetAllSpecialsAdminAsync();

        NMDataTable? table = await Specials(MediaPermissionKeys.SpecialsManage).Specials(null);

        DashboardPages.Ids(table).Should().Equal(old.Select(special => $"special_{special.Id}"));
        DashboardPages.Column(table, "title").Should().Equal("Alpha", "Beta");
        DashboardPages.Column(table, "creator").Should().Equal("zed", string.Empty);
    }

    [Fact]
    public async Task Specials_SortByOrderDescending_OrdersByNumber()
    {
        NMDataTable? table = await Specials(MediaPermissionKeys.SpecialsManage)
            .Specials(new() { Key = "order", Descending = true });

        DashboardPages.Column(table, "title").Should().Equal("Beta", "Alpha");
    }

    [Fact]
    public async Task Specials_CallerWithoutTheSpecialsRight_GetsNoData()
    {
        (await Specials(MediaPermissionKeys.DevicesManage).Specials(null)).Should().BeNull();
    }

    private static PluginInfo PluginOf(string name, string version, PluginStatus status) =>
        new()
        {
            Id = Ulid.NewUlid(),
            Name = name,
            Description = "made up",
            Version = Version.Parse(version),
            Status = status,
            Trusted = true,
        };

    private static PluginsPageController Plugins(params string[] rights)
    {
        Mock<IPluginManager> manager = new();
        manager
            .Setup(value => value.GetInstalledPlugins())
            .Returns([
                PluginOf("Zeta", "1.2.0", PluginStatus.Active),
                PluginOf("Alpha", "0.9.0", PluginStatus.Disabled),
            ]);

        return new(manager.Object, Mock.Of<IPluginWrites>())
        {
            ControllerContext = DashboardPages.As(rights),
        };
    }

    [Fact]
    public async Task Plugins_Manager_ListsTheInstalledPluginsByNameWithRawCells()
    {
        NMDataTable? table = await Plugins(MediaPermissionKeys.PluginsManage).Plugins(null);

        DashboardPages.Column(table, "name").Should().Equal("Alpha", "Zeta");
        DashboardPages.Column(table, "version").Should().Equal("0.9.0", "1.2.0");
        DashboardPages.Column(table, "status").Should().Equal("Disabled", "Active");
        DashboardPages.Column(table, "trusted").Should().Equal(Raw.Flag(true), Raw.Flag(true));
    }

    [Fact]
    public async Task Plugins_SortByVersionDescending_OrdersByText()
    {
        NMDataTable? table = await Plugins(MediaPermissionKeys.PluginsManage)
            .Plugins(new() { Key = "version", Descending = true });

        DashboardPages.Column(table, "name").Should().Equal("Zeta", "Alpha");
    }

    [Fact]
    public async Task Plugins_CallerWithoutThePluginsRight_GetsNoData()
    {
        (await Plugins(MediaPermissionKeys.DevicesManage).Plugins(null)).Should().BeNull();
    }

    private static async Task<List<string>> TellsAfter<TEvent>(TEvent ending)
        where TEvent : IEvent
    {
        Mock<IChangePublisher> publisher = new();
        List<string> told = [];
        publisher
            .Setup(value => value.ToEveryone(It.IsAny<Change>()))
            .Callback<Change>(change => told.AddRange(change.Changed ?? []))
            .Returns(Task.CompletedTask);
        InMemoryEventBus bus = new();
        using DashboardChanges changes = new(bus, publisher.Object);

        await bus.PublishAsync(ending);

        return told;
    }

    [Fact]
    public async Task DashboardChanges_PermissionsChange_TellsEveryoneThatUsersChanged()
    {
        List<string> told = await TellsAfter(
            new UserPermissionsChangedEvent { UserId = Other, ChangedBy = DashboardPages.Caller }
        );

        told.Should().Contain(nameof(User));
    }

    [Fact]
    public async Task DashboardChanges_InboxItemDetected_TellsEveryoneThatInboxChanged()
    {
        List<string> told = await TellsAfter(
            new InboxItemDetectedEvent
            {
                Id = "a",
                DetectedType = "movie",
                Confidence = "high",
                Status = "NeedsReview",
            }
        );

        told.Should().Contain(nameof(InboxItem));
    }

    [Fact]
    public async Task DashboardChanges_InboxItemUpdated_TellsEveryoneThatInboxChanged()
    {
        List<string> told = await TellsAfter(
            new InboxItemUpdatedEvent { Id = "a", Status = "Dismissed" }
        );

        told.Should().Contain(nameof(InboxItem));
    }

    [Fact]
    public async Task DashboardChanges_PluginLoaded_TellsEveryoneThatPluginsChanged()
    {
        List<string> told = await TellsAfter(
            new PluginLoadedEvent
            {
                PluginId = "a",
                PluginName = "Alpha",
                Version = "1.0.0",
            }
        );

        told.Should().Contain(nameof(PluginInfo));
    }

    [Fact]
    public async Task DashboardChanges_PluginDisabled_TellsEveryoneThatPluginsChanged()
    {
        List<string> told = await TellsAfter(
            new PluginDisabledEvent { PluginId = "a", PluginName = "Alpha" }
        );

        told.Should().Contain(nameof(PluginInfo));
    }

    [Fact]
    public async Task DashboardChanges_DeviceChanged_TellsEveryoneThatDevicesChanged()
    {
        List<string> told = await TellsAfter(
            new DeviceChangedEvent { DeviceId = Ulid.NewUlid().ToString() }
        );

        told.Should().Contain(typeof(DeviceData).Name);
    }

    [Fact]
    public async Task DashboardChanges_SpecialChanged_TellsEveryoneThatSpecialsChanged()
    {
        List<string> told = await TellsAfter(
            new SpecialChangedEvent { SpecialId = Ulid.NewUlid().ToString() }
        );

        told.Should().Contain(nameof(Special));
    }

    [Fact]
    public async Task DashboardChanges_LiveSessionChanged_TellsEveryoneThatSessionsChanged()
    {
        List<string> told = await TellsAfter(
            new LiveSessionChangedEvent { SessionId = Guid.NewGuid().ToString() }
        );

        told.Should().Contain(nameof(LiveSessionSnapshot));
    }

    [Fact]
    public void LogChange_LineWritten_TellsEveryoneThatLogsChanged()
    {
        Mock<IChangePublisher> publisher = new();
        List<string> told = [];
        publisher
            .Setup(value => value.ToEveryone(It.IsAny<Change>()))
            .Callback<Change>(change => told.AddRange(change.Changed ?? []))
            .Returns(Task.CompletedTask);
        using LogChange logs = new(publisher.Object);

        logs.OnLogEmitted(new() { Type = "App" });

        told.Should().Contain(nameof(LogEntry));
    }

    [Fact]
    public void Filters_OfTheLogsPage_WaitOnALogEntrySoANewTypeShowsUp()
    {
        typeof(LogsPageController)
            .GetMethod(nameof(LogsPageController.Filters))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<LogEntry>), false)
            .Should()
            .ContainSingle();
    }

    [Fact]
    public void Slots_OfLogsAndLiveSessions_WaitOnTheEntityTheirSenderChanges()
    {
        typeof(LogsPageController)
            .GetMethod(nameof(LogsPageController.Logs))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<LogEntry>), false)
            .Should()
            .ContainSingle();
        typeof(LiveSessionsPageController)
            .GetMethod(nameof(LiveSessionsPageController.Sessions))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<LiveSessionSnapshot>), false)
            .Should()
            .ContainSingle();
    }

    [Fact]
    public void Slots_WaitOnTheEntityTheirSenderChanges()
    {
        typeof(UsersPageController)
            .GetMethod(nameof(UsersPageController.Users))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<User>), false)
            .Should()
            .ContainSingle();
        typeof(InboxPageController)
            .GetMethod(nameof(InboxPageController.Items))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<InboxItem>), false)
            .Should()
            .ContainSingle();
        typeof(PluginsPageController)
            .GetMethod(nameof(PluginsPageController.Plugins))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<PluginInfo>), false)
            .Should()
            .ContainSingle();
    }
}
