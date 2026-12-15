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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media.Activity;
using NoMercy.Problems;
using NoMercy.Rune;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Pages.Dashboard;

/// <summary>One place the dashboard home sends a user to, and the right that place needs (none: every dashboard user).</summary>
public sealed record Shortcut(
    string Key,
    string Label,
    string Route,
    string? Right = null,
    bool NeedsDiscDrive = false
);

/// <summary>The landing page of the dashboard: the server, how much it holds, recent activity and a way into every dashboard page.</summary>
[Authorize(Policy = MediaPermissionKeys.ServerStatus)]
[Tags("Dashboard Home")]
[Page("pages/dashboard", Title = "Dashboard")]
public class HomePageController(
    IServerStatus status,
    AdminQueries queries,
    ActivityFeedReader feed,
    IDriveMonitor drives
) : StatusPage
{
    public const string ShutdownId = "shutdown";
    public const string RestartId = "restart";
    private const int InboxLimit = 500;

    public static readonly IReadOnlyList<Shortcut> Shortcuts =
    [
        new("system", "System", "/dashboard/system", MediaPermissionKeys.ServerStatus),
        new("encoding", "Encoding", "/dashboard/encoding"),
        new("activity", "Activity", "/dashboard/activity", MediaPermissionKeys.ActivityRead),
        new("libraries", "Libraries", "/dashboard/libraries"),
        new("users", "Users", "/dashboard/users", MediaPermissionKeys.UsersManage),
        new("devices", "Devices", "/dashboard/devices", MediaPermissionKeys.DevicesManage),
        new(
            "configuration",
            "Configuration",
            "/dashboard/configuration",
            MediaPermissionKeys.ServerConfigure
        ),
        new("logs", "Logs", "/dashboard/logs"),
        new("specials", "Specials", "/dashboard/specials"),
        new("recommendations", "Recommendations", "/dashboard/recommendations/movies"),
        new("ripper", "Ripper", "/dashboard/ripper", NeedsDiscDrive: true),
        new("incomplete-encodes", "Incomplete encodes", "/dashboard/incomplete-encodes"),
        new("live-sessions", "Live sessions", "/dashboard/live-sessions"),
        new(
            "notifications",
            "Notifications",
            "/dashboard/notifications",
            MediaPermissionKeys.NotificationsSend
        ),
        new("inbox", "Inbox", "/dashboard/inbox"),
        new("storage", "Storage", "/dashboard/storage", MediaPermissionKeys.DriversRead),
        new(
            "storage-usage",
            "Storage usage",
            "/dashboard/storage/usage",
            MediaPermissionKeys.StorageManage
        ),
        new("backups", "Backups", "/dashboard/backups"),
        new("intake", "Intake", "/dashboard/intake"),
        new("encoding-history", "Encoding history", "/dashboard/encoding-history"),
        new("encoder-profiles", "Encoder profiles", "/dashboard/encoderprofiles"),
        new("plugins", "Plugins", "/dashboard/plugins"),
        new("content-analysis", "Content analysis", "/dashboard/content-analysis"),
        new("distribution", "Distribution", "/dashboard/distribution"),
        new("reclaim", "Reclaim", "/dashboard/reclaim"),
        new("hardware", "Hardware", "/dashboard/hardware"),
        new("jobs", "Server tasks", "/dashboard/jobs"),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMDataTable?> Server()
    {
        ServerFacts facts = await status.Info(Aborted);

        return Facts(MediaPermissionKeys.ServerInfo, ColumnKind.Text, () =>
            [
                new("server", "Server", facts.Name),
                new("version", "Version", facts.Version ?? string.Empty),
                new("os", "System", facts.Os),
                new("arch", "Architecture", facts.Arch),
            ]
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [
        UpdateOn(When.PageLoad),
        UpdateOn<Library>,
        UpdateOn<User>,
        UpdateOn<DeviceData>,
        UpdateOn<InboxItem>
    ]
    public async Task<NMDataTable?> Counts()
    {
        IEnumerable<StatusRow> rows = await CountRows();
        return Facts(MediaPermissionKeys.ServerInfo, ColumnKind.Number, () => rows);
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMDataTable? Links() =>
        Facts(MediaPermissionKeys.ServerInfo, ColumnKind.Link, () =>
            VisibleShortcuts(Shortcuts, drives.GetDrives().Count > 0, right =>
                    ClientInfo.Account.Can(right)
                )
                .Select(shortcut => new StatusRow(
                    shortcut.Key,
                    shortcut.Label,
                    shortcut.Route,
                    shortcut.Route
                ))
        );

    /// <summary>The shortcuts this viewer may use; the disc ones need a disc drive the server can reach.</summary>
    public static IEnumerable<Shortcut> VisibleShortcuts(
        IEnumerable<Shortcut> all,
        bool hasDiscDrive,
        Func<string, bool> can
    ) =>
        all.Where(shortcut =>
            (shortcut.Right is null || can(shortcut.Right))
            && (!shortcut.NeedsDiscDrive || hasDiscDrive)
        );

    [Slot]
    [UpdateOn<ActivityLog>]
    [UpdateOn(When.PageLoad)]
    [ShowFor(Screen.Desktop, Screen.Phone, Screen.Tv)]
    public Task<IEnumerable<NMActivityItem>> Recent() => RecentActivity(feed);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMButton? Power() =>
        Button(
            MediaPermissionKeys.ServerPower,
            "Shut the server down",
            UiActions.Request<HomePageController>(ShutdownId, nameof(Shutdown))
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMButton? Restart() =>
        Button(
            MediaPermissionKeys.ServerPower,
            "Restart the server",
            UiActions.Request<HomePageController>(RestartId, nameof(RestartServer))
        );

    // The stop runs after the answer is sent, so the caller still gets it.
    [HttpPost("restart")]
    public WriteAnswer RestartServer()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.ServerPower))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        WriteResult<Action> result = status.BeginRestart();
        Action complete = result.OrThrow();
        HttpContext.Response.OnCompleted(() =>
        {
            complete();
            return Task.CompletedTask;
        });
        return new() { Message = Words.Verbatim(result.Message) };
    }

    [HttpPost("shutdown")]
    public WriteAnswer Shutdown()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.ServerPower))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        WriteResult<bool> result = status.Shutdown();
        result.OrThrow();
        return new() { Message = Words.Verbatim(result.Message) };
    }

    private async Task<IEnumerable<StatusRow>> CountRows() =>
        [
            new(
                "libraries",
                "Libraries",
                Raw.Number((await queries.Libraries(ClientInfo.Account.UserId(), Aborted)).Count)
            ),
            .. await ManagedCounts(),
            new(
                "inbox",
                "Inbox items",
                Raw.Number((await queries.Inbox(null, InboxLimit, Aborted)).Count)
            ),
        ];

    private async Task<IEnumerable<StatusRow>> ManagedCounts()
    {
        List<StatusRow> rows = [];

        if (ClientInfo.Account.Can(MediaPermissionKeys.UsersManage))
            rows.Add(new("users", "Users", Raw.Number((await queries.Users(Aborted)).Count)));

        if (ClientInfo.Account.Can(MediaPermissionKeys.DevicesManage))
            rows.Add(
                new("devices", "Devices", Raw.Number((await queries.AllDevices(Aborted)).Count))
            );

        return rows;
    }
}
