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

using Microsoft.AspNetCore.Mvc;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Dashboard.Admin;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Data.ServerBackups;
using NoMercy.Kit.Own;
using NoMercy.MediaProcessing.Reclaim;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Service.Dashboard;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

/// <summary>The backups and reclaim pages hold the rows of the endpoints they sit beside, read through the same services.</summary>
[Trait("Category", "Unit")]
public sealed class BackupsAndReclaimPagesTests
{
    private static readonly DateTime Made = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);

    private static BackupSetSummary SetOf(string id, int days, long bytes, string reason) =>
        new(
            id,
            Made.AddDays(days),
            reason,
            "1.4.0",
            bytes,
            [
                new BackupManifestDatabase { Name = "media", Size = bytes / 2 },
                new BackupManifestDatabase { Name = "queue", Size = bytes / 4 },
            ],
            3
        );

    private static BackupsPageController BackupsPage(
        List<BackupSetSummary> sets,
        params string[] rights
    )
    {
        Mock<IBackupService> service = new();
        service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(sets);

        return new(new BackupSource(service.Object), DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(rights),
        };
    }

    [Fact]
    public async Task Backups_HoldsTheSetsOfTodaysEndpointNewestFirst()
    {
        List<BackupSetSummary> sets =
        [
            SetOf("set-b", -2, 4_000, "nightly"),
            SetOf("set-c", 0, 8_000, BackupsController.ManualReason),
            SetOf("set-a", -9, 2_000, "nightly"),
        ];
        List<BackupSetDto> today = [.. sets.Select(BackupSetDto.From)];

        NMDataTable? table = await BackupsPage(sets, MediaPermissionKeys.BackupsManage)
            .Backups(null);

        Assert.Equal(["backup_set-c", "backup_set-b", "backup_set-a"], DashboardPages.Ids(table));
        Assert.Equal(
            [.. today.OrderByDescending(set => set.CreatedAt).Select(set => set.Size.ToString())],
            DashboardPages.Column(table, "size")
        );
        Assert.Equal(
            [
                .. today
                    .OrderByDescending(set => set.CreatedAt)
                    .Select(set => set.Databases.Count.ToString()),
            ],
            DashboardPages.Column(table, "databases")
        );
        Assert.Equal(
            [
                .. today
                    .OrderByDescending(set => set.CreatedAt)
                    .Select(set => set.ConfigFileCount.ToString()),
            ],
            DashboardPages.Column(table, "config_files")
        );
        Assert.Equal(
            [.. today.OrderByDescending(set => set.CreatedAt).Select(set => set.Reason)],
            DashboardPages.Column(table, "reason")
        );
        Assert.Equal("2026-12-10T20:00:00.0000000Z", DashboardPages.Cell(table!, 0, "created_at"));
    }

    [Fact]
    public async Task Backups_ForACallerWithoutTheBackupsRight_IsNothing()
    {
        Assert.Null(await BackupsPage([SetOf("set-a", 0, 1_000, "nightly")]).Backups(null));
    }

    private static List<ReclaimableItem> Found() =>
        [
            new(
                "item-1",
                "Harbor Lights",
                "movie",
                "/media/films/harbor",
                "/served/harbor",
                ReclaimKind.ReclaimableHls,
                ["/media/films/harbor/a.mkv", "/media/films/harbor/b.mkv"],
                7_000_000
            ),
            new(
                "item-2",
                "Night Shift",
                "tv",
                "/media/shows/night",
                "/served/night",
                ReclaimKind.OrphanPartial,
                ["/media/shows/night/e1.mkv"],
                1_500_000
            ),
        ];

    private static ReclaimPageController ReclaimPage(
        List<ReclaimableItem> items,
        params string[] rights
    )
    {
        Mock<IReclaimScanService> scans = new();
        scans.SetupGet(s => s.Latest).Returns(new ReclaimScanResult(items, [], 8_500_000, 0));

        return new(new ReclaimSource(scans.Object), DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(rights),
        };
    }

    [Fact]
    public async Task Reclaim_HoldsTheItemsOfTodaysEndpoint()
    {
        List<ReclaimableItem> found = Found();
        Mock<IReclaimScanService> scans = new();
        scans.SetupGet(s => s.Latest).Returns(new ReclaimScanResult(found, [], 8_500_000, 0));
        JArray today = (JArray)
            JObject.FromObject(
                ((OkObjectResult)new ReclaimController(scans.Object).Index()).Value!
            )["items"]!;

        NMDataTable? table = await ReclaimPage(found, MediaPermissionKeys.ReclaimManage)
            .Items(null);

        Assert.Equal(
            [.. today.Select(item => $"reclaim_{item["id"]}").Order()],
            [.. DashboardPages.Ids(table).Order()]
        );
        List<JToken> biggestFirst =
        [
            .. today.OrderByDescending(item => (long)item["reclaimableBytes"]!),
        ];
        Assert.Equal(
            [.. biggestFirst.Select(item => (string)item["title"]!)],
            DashboardPages.Column(table, "title")
        );
        Assert.Equal(
            [.. biggestFirst.Select(item => (string)item["reclaimableBytes"]!)],
            DashboardPages.Column(table, "reclaimable")
        );
        Assert.Equal(
            [.. biggestFirst.Select(item => (string)item["targetCount"]!)],
            DashboardPages.Column(table, "targets")
        );
        Assert.Equal(
            [.. biggestFirst.Select(item => (string)item["kind"]!)],
            DashboardPages.Column(table, "kind")
        );
    }

    [Fact]
    public async Task Reclaim_BeforeTheFirstScan_HasNoRows()
    {
        Mock<IReclaimScanService> scans = new();
        ReclaimPageController page = new(new ReclaimSource(scans.Object), DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ReclaimManage),
        };

        Assert.Empty(DashboardPages.Ids(await page.Items(null)));
    }

    [Fact]
    public async Task Reclaim_ForACallerWithoutTheReclaimRight_IsNothing()
    {
        Assert.Null(await ReclaimPage(Found()).Items(null));
    }
}
