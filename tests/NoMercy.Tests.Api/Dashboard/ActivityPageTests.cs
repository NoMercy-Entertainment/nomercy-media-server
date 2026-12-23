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

using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Drawers;
using NoMercy.Pages.Media.Activity;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;
using NoMercyQueue.Core.Interfaces;
using Xunit;
using Device = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>The activity page names people: only the owner may read anyone's rows or the filter lists.</summary>
[Trait("Category", "Unit")]
public class ActivityPageTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly IDbContextFactory<MediaContext> _factory;

    private readonly Guid _viewer = Guid.NewGuid();
    private readonly Guid _otherUser = Guid.NewGuid();
    private readonly Ulid _viewerDevice = Ulid.NewUlid();
    private readonly Ulid _otherDevice = Ulid.NewUlid();

    public ActivityPageTests()
    {
        _connection = new("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using (MediaContext ctx = new(_options))
        {
            ctx.Database.EnsureCreated();
            ctx.Users.AddRange(
                new User
                {
                    Id = _viewer,
                    Name = "Viewer Person",
                    Email = "viewer@example.com",
                },
                new User
                {
                    Id = _otherUser,
                    Name = "Other Person",
                    Email = "other@example.com",
                }
            );
            ctx.Devices.AddRange(
                new Device
                {
                    Id = _viewerDevice,
                    DeviceId = "device-0001",
                    Name = "Phone",
                    Type = "mobile",
                    Ip = "192.0.2.10",
                    OwnerUserId = _viewer,
                },
                new Device
                {
                    Id = _otherDevice,
                    DeviceId = "device-0002",
                    Name = "Television",
                    CustomName = "Living Room",
                    Type = "tv",
                    OwnerUserId = _otherUser,
                }
            );
            ctx.SaveChanges();
        }

        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));
        _factory = factory.Object;
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Feed_NonOwnerNamesAnotherUser_SeesOnlyTheirOwnRows()
    {
        Seed(Row(_viewer, _viewerDevice, "playback.stream_started"));
        Seed(Row(_otherUser, _otherDevice, "playback.stream_resumed"));
        Seed(Row(null, null, "encoder.queued", ActivityCategory.Encoder));

        List<NMActivityItem> items = await Feed(owner: false, new() { UserId = _otherUser });

        items.Select(item => item.Kind).Should().Equal("playback.stream_started");
        items[0].UserName.Should().Be("Viewer Person");
    }

    [Fact]
    public async Task Feed_Owner_SeesEveryUsersRowsAndTheServersOwnWork()
    {
        Seed(Row(_viewer, _viewerDevice, "playback.stream_started"));
        Seed(Row(_otherUser, _otherDevice, "playback.stream_resumed"));
        Seed(Row(null, null, "encoder.queued", ActivityCategory.Encoder));

        List<NMActivityItem> items = await Feed(owner: true, null);

        items
            .Select(item => item.Kind)
            .Should()
            .BeEquivalentTo("playback.stream_started", "playback.stream_resumed", "encoder.queued");
    }

    [Fact]
    public async Task Feed_OwnerFiltersByUser_SeesOnlyThatUsersRows()
    {
        Seed(Row(_viewer, _viewerDevice, "playback.stream_started"));
        Seed(Row(_otherUser, _otherDevice, "playback.stream_resumed"));

        List<NMActivityItem> items = await Feed(owner: true, new() { UserId = _otherUser });

        items.Select(item => item.Kind).Should().Equal("playback.stream_resumed");
        items[0].DeviceName.Should().Be("Living Room");
    }

    [Fact]
    public async Task Feed_OwnerFiltersByDeviceAndCategory_SeesOnlyRowsMatchingBoth()
    {
        Seed(Row(_otherUser, _otherDevice, "playback.stream_resumed"));
        Seed(Row(_otherUser, _otherDevice, "connection.connected", ActivityCategory.Connection));
        Seed(Row(_viewer, _viewerDevice, "playback.stream_started"));

        List<NMActivityItem> items = await Feed(
            owner: true,
            new() { DeviceId = _otherDevice, Category = ActivityCategory.Playback }
        );

        items.Select(item => item.Kind).Should().Equal("playback.stream_resumed");
    }

    [Fact]
    public async Task Feed_FeedSizeSettingIsTwo_ShowsTheTwoNewestRows()
    {
        Seed(Row(_viewer, _viewerDevice, "oldest", minutesAgo: 30));
        Seed(Row(_viewer, _viewerDevice, "middle", minutesAgo: 20));
        Seed(Row(_viewer, _viewerDevice, "newest", minutesAgo: 10));

        List<NMActivityItem> items = await Feed(owner: true, null, feedSize: "2");

        items.Select(item => item.Kind).Should().Equal("newest", "middle");
    }

    [Fact]
    public async Task Feed_NextPart_GoesOnWithTheSameFilterAndEndsWithoutAMark()
    {
        Seed(Row(_otherUser, _otherDevice, "oldest", minutesAgo: 30));
        Seed(Row(_viewer, _viewerDevice, "someone else's", minutesAgo: 20));
        Seed(Row(_otherUser, _otherDevice, "newest", minutesAgo: 10));

        NMContainer first = await Page(owner: true, feedSize: "1")
            .Feed(new() { UserId = _otherUser });
        NMContainer second = await Page(owner: true, feedSize: "2").Feed(null, MarkOf(first));

        first.ItemsOf<NMActivityItem>().Select(item => item.Kind).Should().Equal("newest");
        second.ItemsOf<NMActivityItem>().Select(item => item.Kind).Should().Equal("oldest");
        MarkOf(second).Should().BeNull();
    }

    [Fact]
    public async Task Feed_NonOwnerSendsAnOwnersMark_StillSeesOnlyTheirOwnRows()
    {
        Seed(Row(_otherUser, _otherDevice, "not theirs", minutesAgo: 30));
        Seed(Row(_viewer, _viewerDevice, "theirs", minutesAgo: 20));
        Seed(Row(_otherUser, _otherDevice, "newest", minutesAgo: 10));

        NMContainer ownersPart = await Page(owner: true, feedSize: "1").Feed(null);
        NMContainer part = await Page(owner: false).Feed(null, MarkOf(ownersPart));

        part.ItemsOf<NMActivityItem>().Select(item => item.Kind).Should().Equal("theirs");
    }

    [Theory]
    [InlineData(Screen.Phone, "row", "column")]
    [InlineData(Screen.Tablet, "row", "column")]
    [InlineData(Screen.Desktop, "column", "cards")]
    [InlineData(Screen.Tv, "column", "column")]
    public async Task Page_EachScreen_GetsItsOwnLayoutForTheFiltersAndTheList(
        Screen screen,
        string filters,
        string list
    )
    {
        ActivityPageController page = Page(owner: true, screen: screen);

        (await page.Filters(null)).Layout.Should().Be(filters);
        (await page.Feed(null)).Layout.Should().Be(list);
    }

    [Fact]
    public async Task Feed_DeviceAddress_IsSentOnlyWhenItIsKnown()
    {
        Seed(Row(_viewer, _viewerDevice, "known", minutesAgo: 10));
        Seed(Row(_otherUser, _otherDevice, "unknown", minutesAgo: 20));

        List<NMActivityItem> items = await Feed(owner: true, null);

        items.Select(item => item.Address).Should().Equal("192.0.2.10", null);
    }

    private static string? MarkOf(NMContainer part) => ((IHasNext)part).After;

    [Fact]
    public async Task Filters_NonOwner_GetsNoFilterThatCouldNameOtherPeople()
    {
        List<NMActivityFilter> filters = (
            await Page(owner: false, screen: Screen.Phone).Filters(null)
        ).ItemsOf<NMActivityFilter>();

        filters.Select(filter => filter.Name).Should().Equal("problems");
    }

    [Theory]
    [InlineData(Screen.Desktop)]
    [InlineData(Screen.Tv)]
    public async Task Filters_OwnerOnAWideScreen_GetsOnlyTheProblemsBox(Screen screen)
    {
        List<NMActivityFilter> filters = (
            await Page(owner: true, screen: screen).Filters(null)
        ).ItemsOf<NMActivityFilter>();

        filters.Select(filter => filter.Name).Should().Equal("problems");
    }

    [Fact]
    public async Task Filters_OwnerOnATablet_GetsTheOwnerFiltersToo()
    {
        List<NMActivityFilter> filters = (
            await Page(owner: true, screen: Screen.Tablet).Filters(null)
        ).ItemsOf<NMActivityFilter>();

        filters.Should().HaveCount(4);
    }

    [Fact]
    public async Task Filters_ProblemsOnlyIsOn_TheBoxHasOneChoiceAndItIsSelected()
    {
        NMActivityFilter problems = (await Filters(new() { ProblemsOnly = true })).Last();

        Options(problems).Should().Equal(Option("true", ActivityPageController.ProblemsLabel));
        problems.Selected.Should().Be("true");
    }

    [Fact]
    public async Task Filters_ProblemsOnlyIsOff_TheBoxIsNotSelected()
    {
        NMActivityFilter problems = (await Filters(null)).Last();

        problems.Selected.Should().BeNull();
    }

    [Fact]
    public async Task Feed_ProblemsOnly_EveryPartHoldsOnlyRowsThatFailed()
    {
        Seed(Problem("older problem", minutesAgo: 30));
        Seed(Row(_viewer, _viewerDevice, "went well", minutesAgo: 20));
        Seed(Problem("newer problem", minutesAgo: 10));

        NMContainer first = await Page(owner: true, feedSize: "1")
            .Feed(new() { ProblemsOnly = true });
        NMContainer second = await Page(owner: true, feedSize: "2").Feed(null, MarkOf(first));

        first.ItemsOf<NMActivityItem>().Select(item => item.Kind).Should().Equal("newer problem");
        second.ItemsOf<NMActivityItem>().Select(item => item.Kind).Should().Equal("older problem");
    }

    private ActivityLog Problem(string type, int minutesAgo)
    {
        ActivityLog problem = Row(_viewer, _viewerDevice, type, minutesAgo: minutesAgo);
        problem.Success = false;
        return problem;
    }

    [Fact]
    public async Task Filters_Owner_GetsUserDeviceAndCategoryOptionsAsValueAndLabel()
    {
        List<NMActivityFilter> filters = await Filters(new() { DeviceId = _otherDevice });

        filters
            .Select(filter => filter.Name)
            .Should()
            .Equal("user_id", "device_id", "category", "problems");
        Options(filters[0])
            .Should()
            .Equal(
                Option(_otherUser.ToString(), "Other Person"),
                Option(_viewer.ToString(), "Viewer Person")
            );
        Options(filters[1])
            .Should()
            .Equal(
                Option(_otherDevice.ToString(), "Living Room"),
                Option(_viewerDevice.ToString(), "Phone")
            );
        filters[0].Selected.Should().BeNull();
        filters[1].Selected.Should().Be(_otherDevice.ToString());
        Options(filters[2])
            .Select(option => option.Value)
            .Should()
            .Equal(Enum.GetNames<ActivityCategory>());
    }

    [Fact]
    public async Task Filters_DevicesShareAName_EachLabelSaysWhoseItIs()
    {
        Ulid viewerBrowser = AddDevice("Test Browser", _viewer);
        // Two ids made in one millisecond have no set order, so the number follows the sorted ids.
        Ulid[] others =
        [
            .. new[]
            {
                AddDevice("Test Browser", _otherUser),
                AddDevice("Test Browser", _otherUser),
            }.Order(),
        ];
        Ulid otherBrowser = others[0];
        Ulid secondOtherBrowser = others[1];

        List<NMActivityFilter> filters = await Filters(null);

        Options(filters[1])
            .Should()
            .Contain(Option(viewerBrowser.ToString(), "Test Browser · Viewer Person"))
            .And.Contain(Option(otherBrowser.ToString(), "Test Browser · Other Person · 1"))
            .And.Contain(Option(secondOtherBrowser.ToString(), "Test Browser · Other Person · 2"))
            .And.Contain(Option(_viewerDevice.ToString(), "Phone"));
    }

    private Ulid AddDevice(string name, Guid owner)
    {
        Ulid id = Ulid.NewUlid();
        using MediaContext ctx = new(_options);
        ctx.Devices.Add(
            new Device
            {
                Id = id,
                DeviceId = $"device-{id}",
                Name = name,
                Type = "web",
                OwnerUserId = owner,
            }
        );
        ctx.SaveChanges();
        return id;
    }

    [Fact]
    public async Task Feed_Row_GoesOutAsTheKitItemWithItsTimeInUtc()
    {
        Seed(Row(_viewer, _viewerDevice, "playback.stream_started", minutesAgo: 5));

        NMActivityItem item = (await Feed(owner: true, null)).Single();

        item.Category.Should().Be(nameof(ActivityCategory.Playback));
        item.Success.Should().BeTrue();
        item.ErrorCode.Should().BeNull();
        item.DeviceName.Should().Be("Phone");
        item.Time.Should().EndWith("Z");
        DateTime
            .Parse(item.Time!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            .Should()
            .BeCloseTo(DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromMinutes(1));
    }

    private static IReadOnlyList<ActivityOption> Options(NMActivityFilter filter) =>
        filter.Options.Should().BeAssignableTo<IReadOnlyList<ActivityOption>>().Subject;

    private static ActivityOption Option(string value, string label) =>
        new() { Value = value, Label = label };

    [Fact]
    public async Task Filters_Owner_EachFilterAsksTheFeedSlotAgain()
    {
        List<NMActivityFilter> filters = await Filters(null);

        filters.Should().HaveCount(4);
        filters
            .Select(filter => filter.Action.Should().BeOfType<ActionData>().Subject)
            .Select(action => (action.Kind, action.Method, action.Target))
            .Should()
            .AllBeEquivalentTo(("request", "QUERY", "/pages/dashboard/activity/Feed"));
    }

    [Fact]
    public void About_Owner_SaysTheySeeEveryone()
    {
        NMDrawer drawer = Page(owner: true).About();

        drawer.BodyText?.Key.Should().Be(ActivityPageController.OwnerAbout);
        drawer.Title?.Key.Should().Be(ActivityPageController.AboutLabel);
    }

    [Fact]
    public void About_NonOwner_SaysTheySeeOnlyTheirOwn()
    {
        Page(owner: false).About().BodyText?.Key.Should().Be(ActivityPageController.ModeratorAbout);
    }

    [Fact]
    public void AboutButton_OnPress_OpensTheAboutDrawerById()
    {
        NMButton button = Page(owner: true).AboutButton();

        ActionData press = button.On.Should().ContainKey(Triggers.Press).WhoseValue;

        press.Kind.Should().Be(DrawerActions.OpenKind);
        press.Target.Should().Be("/pages/dashboard/activity/About#about");
    }

    [Fact]
    public void AboutButton_IsQuiet_TheListIsThePageTask()
    {
        Page(owner: true).AboutButton().Variant.Should().Be("secondary");
    }

    private async Task<List<NMActivityItem>> Feed(
        bool owner,
        ActivityFeedRequest? filter,
        string? feedSize = null
    ) => (await Page(owner, feedSize).Feed(filter)).ItemsOf<NMActivityItem>();

    private async Task<List<NMActivityFilter>> Filters(ActivityFeedRequest? filter) =>
        (await Page(owner: true, screen: Screen.Phone).Filters(filter)).ItemsOf<NMActivityFilter>();

    private async Task<List<NMActivityItem>> MyFeed(bool owner, Guid? userId = null) =>
        (await MyPage(owner, userId).Feed()).ItemsOf<NMActivityItem>();

    [Fact]
    public async Task MyFeed_Owner_SeesOnlyTheirOwnRows()
    {
        Seed(Row(_viewer, _viewerDevice, "playback.stream_started"));
        Seed(Row(_otherUser, _otherDevice, "playback.stream_resumed"));
        Seed(Row(null, null, "encoder.queued", ActivityCategory.Encoder));

        List<NMActivityItem> items = await MyFeed(owner: true);

        items.Select(item => item.Kind).Should().Equal("playback.stream_started");
    }

    [Fact]
    public async Task MyFeed_PlainUser_SeesOnlyTheirOwnRowsAndTheOtherUserSeesTheirs()
    {
        Seed(Row(_viewer, _viewerDevice, "playback.stream_started"));
        Seed(Row(_otherUser, _otherDevice, "playback.stream_resumed"));

        List<NMActivityItem> viewerItems = await MyFeed(owner: false);
        List<NMActivityItem> otherItems = await MyFeed(owner: false, _otherUser);

        viewerItems.Select(item => item.Kind).Should().Equal("playback.stream_started");
        otherItems.Select(item => item.Kind).Should().Equal("playback.stream_resumed");
    }

    [Fact]
    public void MyActivityPage_PlainViewer_IsNotGatedByTheActivityRight()
    {
        typeof(MyActivityPageController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Select(attribute => attribute.Policy)
            .Should()
            .NotContain(MediaPermissionKeys.ActivityRead)
            .And.Contain(MediaPermissionKeys.MediaRead);
    }

    [Fact]
    public void ActivityPage_IsGatedByTheActivityRight_OnTopOfMediaRead()
    {
        typeof(ActivityPageController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Select(attribute => attribute.Policy)
            .Should()
            .Contain([MediaPermissionKeys.ActivityRead, MediaPermissionKeys.MediaRead]);
    }

    private ActivityPageController Page(
        bool owner,
        string? feedSize = null,
        Screen screen = Screen.Desktop
    ) =>
        new(Reader(feedSize), new ActivityQueries(_factory))
        {
            ControllerContext = ContextFor(owner, _viewer, screen),
        };

    private MyActivityPageController MyPage(bool owner, Guid? userId) =>
        new(Reader(null))
        {
            ControllerContext = ContextFor(owner, userId ?? _viewer, Screen.Desktop),
        };

    private ActivityFeedReader Reader(string? feedSize)
    {
        Mock<IConfigurationStore> config = new();
        config.Setup(c => c.GetValue(ActivityLogSettings.FeedSizeKey)).Returns(feedSize);

        return new(new ActivityQueries(_factory), new ActivityLogSettings(config.Object));
    }

    private static ControllerContext ContextFor(bool owner, Guid userId, Screen screen)
    {
        HashSet<string> permissions = [MediaPermissionKeys.PlaybackRead];
        if (owner)
            permissions.Add(MediaPermissionKeys.ServerWorkload);

        ClientInfo client = new(
            new(userId.ToString(), permissions),
            new(screen, Input.Pointer, new HashSet<string>()),
            "en",
            "US"
        );
        ServiceCollection services = new();
        services.AddSingleton(client);

        return new()
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider(),
            },
        };
    }

    private static ActivityLog Row(
        Guid? userId,
        Ulid? deviceId,
        string type,
        ActivityCategory category = ActivityCategory.Playback,
        int minutesAgo = 1
    ) =>
        new()
        {
            Category = category,
            Type = type,
            Time = DateTime.UtcNow.AddMinutes(-minutesAgo),
            UserId = userId,
            DeviceId = deviceId,
        };

    private void Seed(ActivityLog row)
    {
        using MediaContext ctx = new(_options);
        ctx.ActivityLogs.Add(row);
        ctx.SaveChanges();
    }
}
