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
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Changes;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class EncodingPagesTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static string? GpuOf(int index) =>
        index switch
        {
            1 => "GPU 0",
            _ => null,
        };

    private static void Seed(MediaContext context)
    {
        string[] sizes = ["9", "100", "20"];
        for (int index = 0; index < sizes.Length; index++)
            context.EncodingHistory.Add(
                new()
                {
                    InputPath = $"/media/film-{index}.mkv",
                    OutputPath = $"/out/film-{index}",
                    ProfileName = "Standard",
                    EncoderUsed = "libx264",
                    GpuUsed = GpuOf(index),
                    DurationSeconds = 60.5 + index,
                    InputSizeBytes = long.Parse(sizes[index]),
                    OutputSizeBytes = 5,
                    CompressionRatio = 0.5,
                    AverageSpeed = 1.5,
                    AverageFps = 24,
                    CreatedAt = Now.AddHours(-index),
                }
            );

        context.IncompleteEncodes.AddRange(
            new IncompleteEncode
            {
                MediaId = 11,
                FolderId = "folder-a",
                Title = "Alpha",
                MissingRenditions = "720p\n480p",
                LastError = "disk full",
                AttemptsMade = 3,
                FirstSeenAt = Now.AddDays(-2),
                LastSeenAt = Now.AddDays(-1),
            },
            new IncompleteEncode
            {
                MediaId = 12,
                FolderId = "folder-b",
                Title = "Bravo",
                MissingRenditions = "1080p",
                AttemptsMade = 1,
                FirstSeenAt = Now.AddDays(-3),
                LastSeenAt = Now,
            }
        );
    }

    private static EncodingHistoryPageController History(params string[] rights) =>
        new(new(Database), DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    private static IncompleteEncodesPageController Incomplete(params string[] rights) =>
        new(new(Database), DashboardPages.Settings(), Mock.Of<IIncompleteEncodeWrites>())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task History_Manager_ListsTheRowsOfTheOldEndpointInItsOrder()
    {
        await using MediaContext context = Database.CreateDbContext();
        List<EncodingHistory> old = await new EncodingHistoryRepository(context).GetRecentAsync(
            500
        );

        NMDataTable? table = await History(MediaPermissionKeys.EncoderManage).History(null);

        DashboardPages.Ids(table).Should().Equal(old.Select(entry => entry.Id.ToString()));
        DashboardPages.Cell(table!, 0, "input").Should().Be(old[0].InputPath);
        DashboardPages.Cell(table!, 0, "duration").Should().Be("60.5");
        DashboardPages.Cell(table!, 0, "created_at").Should().Be("2026-12-10T20:00:00.0000000Z");
        DashboardPages.Cell(table!, 1, "gpu").Should().Be("GPU 0");
    }

    [Fact]
    public async Task History_SortBySizeAscending_OrdersByNumberNotByText()
    {
        NMDataTable? table = await History(MediaPermissionKeys.EncoderManage)
            .History(new() { Key = "input_size", Descending = false });

        DashboardPages.Column(table, "input_size").Should().Equal("9", "20", "100");
        table!.SortBy.Should().Be("input_size");
        table.SortDescending.Should().BeFalse();
    }

    [Fact]
    public async Task History_CallerWithoutTheEncoderRight_GetsNoData()
    {
        NMDataTable? table = await History(MediaPermissionKeys.TasksManage).History(null);

        table.Should().BeNull();
    }

    [Fact]
    public async Task Incomplete_TaskManager_ListsTheRowsOfTheOldEndpointLastSeenFirst()
    {
        await using MediaContext context = Database.CreateDbContext();
        List<IncompleteEncode> old = (await new IncompleteEncodeRepository(context).GetAllAsync())
            .OrderByDescending(row => row.LastSeenAt)
            .ToList();

        NMDataTable? table = await Incomplete(MediaPermissionKeys.TasksManage).Incomplete(null);

        DashboardPages.Ids(table).Should().Equal(old.Select(row => $"incomplete_{row.Id}"));
        DashboardPages.Cell(table!, 1, "missing").Should().Be("720p\n480p");
        DashboardPages.Cell(table!, 1, "last_error").Should().Be("disk full");
        DashboardPages.Cell(table!, 0, "last_error").Should().BeEmpty();
        DashboardPages.Cell(table!, 1, "attempts").Should().Be("3");
    }

    [Fact]
    public async Task Incomplete_SortByAttemptsDescending_PutsTheMostAttemptsFirst()
    {
        NMDataTable? table = await Incomplete(MediaPermissionKeys.TasksManage)
            .Incomplete(new() { Key = "attempts", Descending = true });

        DashboardPages.Column(table, "attempts").Should().Equal("3", "1");
    }

    [Fact]
    public async Task Incomplete_CallerWithoutTheTasksRight_GetsNoData()
    {
        NMDataTable? table = await Incomplete(MediaPermissionKeys.EncoderManage).Incomplete(null);

        table.Should().BeNull();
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
    public async Task DashboardChanges_AnEncodeCompletes_TellsEveryoneThatHistoryAndIncompleteChanged()
    {
        List<string> told = await TellsAfter(
            new EncodingCompletedEvent
            {
                JobId = 1,
                OutputPath = "/out/film",
                Duration = TimeSpan.FromSeconds(60),
            }
        );

        told.Should().Contain([nameof(EncodingHistory), nameof(IncompleteEncode)]);
    }

    [Fact]
    public async Task DashboardChanges_AnEncodeFails_TellsEveryoneThatHistoryAndIncompleteChanged()
    {
        List<string> told = await TellsAfter(
            new EncodingFailedEvent
            {
                JobId = 1,
                InputPath = "/media/film.mkv",
                ErrorMessage = "disk full",
            }
        );

        told.Should().Contain([nameof(EncodingHistory), nameof(IncompleteEncode)]);
    }

    [Fact]
    public void Slots_WaitOnTheEntityTheirSenderChanges()
    {
        typeof(EncodingHistoryPageController)
            .GetMethod(nameof(EncodingHistoryPageController.History))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<EncodingHistory>), false)
            .Should()
            .ContainSingle();
        typeof(IncompleteEncodesPageController)
            .GetMethod(nameof(IncompleteEncodesPageController.Incomplete))!
            .GetCustomAttributes(typeof(UpdateOnAttribute<IncompleteEncode>), false)
            .Should()
            .ContainSingle();
    }
}
