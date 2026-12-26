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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Dto;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media;
using NoMercy.Rune;
using Serilog.Events;

namespace NoMercy.Pages.Dashboard.Logs;

/// <summary>The server log, newest lines first. Only a caller with the logs right reads it, as on the old list.
/// The level and type filters are slots of the same page.</summary>
[Authorize(Policy = MediaPermissionKeys.LogsRead)]
[Tags("Dashboard Logs")]
[Page("pages/dashboard/logs", Title = "nav.logs")]
public class LogsPageController(ILogSource source, DashboardTableSettings settings) : MediaPage
{
    private static readonly TableSort Newest = new() { Key = "time", Descending = true };

    private static readonly IReadOnlyList<Column<(int Index, LogEntry Entry)>> Columns =
    [
        new("time", "dashboard.logs.time", ColumnKind.Time, line => Raw.Time(line.Entry.Time)),
        new("level", "dashboard.logs.level",ColumnKind.State, line => line.Entry.Level),
        new("type", "common.type", ColumnKind.Text, line => line.Entry.Type),
        new("message", "common.message",ColumnKind.Text, line => line.Entry.Message),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<LogEntry>]
    public NMContainer? Filters([FromBody] LogsRequest? request)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.LogsRead))
            return null;

        return TableFilter.Group(
            ClientInfo.Device.Screen,
            TableFilter.Of<LogsPageController>(
                LogsRequest.LevelField,
                nameof(Logs),
                Enum.GetNames<LogEventLevel>()
                    .Select(level => new ActivityOption { Value = level, Label = level }),
                request?.Level
            ),
            TableFilter.Of<LogsPageController>(
                LogsRequest.TypeField,
                nameof(Logs),
                source
                    .Types()
                    .Select(type => new ActivityOption
                    {
                        Value = type.Name,
                        Label = type.DisplayName,
                    }),
                request?.Type
            )
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<LogEntry>]
    public async Task<NMDataTable?> Logs([FromBody] LogsRequest? request)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.LogsRead))
            return null;

        List<LogEntry> entries = await source.Newest(settings.RowLimit, entry => request.Matches(entry), Aborted);

        return DashboardTable.Build(
            Columns,
            entries.Select((entry, index) => (Index: index, Entry: entry)),
            line => $"log_{line.Index}",
            _ => null,
            request,
            Newest
        );
    }
}
