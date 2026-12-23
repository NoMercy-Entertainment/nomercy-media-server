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
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Logs;
using NoMercy.Tests.Api.Dashboard;
using Serilog.Events;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class LogsPageTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);

    private sealed class FixedLog(List<LogEntry> entries) : ILogSource
    {
        public Task<List<LogEntry>> Newest(
            int limit,
            Func<LogEntry, bool> match,
            CancellationToken ct
        ) => Task.FromResult(entries.Where(match).Take(limit).ToList());

        public IReadOnlyList<Logger.LogType> Types() =>
            [.. Logger.LogTypes.Values.Where(t => t.Type != "spacer")];
    }

    private static LogEntry Line(
        string type,
        LogEventLevel level,
        string message,
        int minutesAgo
    ) =>
        new()
        {
            Type = type,
            LogLevel = level,
            LogMessage = message,
            Time = Now.AddMinutes(-minutesAgo),
        };

    private static readonly List<LogEntry> Lines =
    [
        Line("encoder", LogEventLevel.Error, "disk is full", 1),
        Line("library", LogEventLevel.Information, "scan done", 2),
        Line("encoder", LogEventLevel.Information, "job started", 3),
    ];

    private static LogsPageController Page(params string[] rights) =>
        new(new FixedLog(Lines), DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Logs_Reader_ListsTheLinesOfTheLogSourceNewestFirstWithRawCells()
    {
        NMDataTable? table = await Page(MediaPermissionKeys.LogsRead).Logs(null);

        DashboardPages.Ids(table).Should().Equal("log_0", "log_1", "log_2");
        DashboardPages.Cell(table!, 0, "message").Should().Be("disk is full");
        DashboardPages.Cell(table!, 0, "level").Should().Be("Error");
        DashboardPages.Cell(table!, 0, "time").Should().Be("2026-12-10T19:59:00.0000000Z");
    }

    [Fact]
    public async Task Logs_FilteredByTypeAndLevel_KeepsTheLinesTheOldListKeeps()
    {
        NMDataTable? table = await Page(MediaPermissionKeys.LogsRead)
            .Logs(new() { Type = "encoder", Level = "Information" });

        DashboardPages.Column(table, "message").Should().Equal("job started");
    }

    [Fact]
    public async Task Logs_SortByMessageAscending_OrdersTheLinesByText()
    {
        NMDataTable? table = await Page(MediaPermissionKeys.LogsRead)
            .Logs(new() { Key = "message", Descending = false });

        DashboardPages
            .Column(table, "message")
            .Should()
            .Equal("disk is full", "job started", "scan done");
    }

    [Fact]
    public async Task Logs_CallerWithoutTheLogsRight_GetsNoData()
    {
        NMDataTable? table = await Page(MediaPermissionKeys.EncoderManage).Logs(null);

        table.Should().BeNull();
    }

    [Fact]
    public void Filters_Reader_GetsTheSixLevelsAndEveryTypeWithoutSpacers()
    {
        List<NMActivityFilter> filters = Page(MediaPermissionKeys.LogsRead)
            .Filters(null)
            .ItemsOf<NMActivityFilter>();

        filters.Select(filter => filter.Name).Should().Equal("level", "type");
        filters[0]
            .Options.Should()
            .NotBeNull()
            .And.Subject.Select(option => option.Value)
            .Should()
            .Equal(Enum.GetNames<LogEventLevel>());
        filters[1]
            .Options.Should()
            .NotBeNull()
            .And.Subject.Select(option => option.Value)
            .Should()
            .NotContain("spacer")
            .And.Contain("encoder");
    }

    [Fact]
    public void Filters_CallerWithoutTheLogsRight_GetsNone()
    {
        Page(MediaPermissionKeys.EncoderManage).Filters(null).Should().BeNull();
    }
}
