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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Tests.Pages.Dashboard;

/// <summary>The made-up caller and settings every dashboard page test builds its page from.</summary>
internal static class DashboardPages
{
    public static readonly Guid Caller = Guid.Parse("00000000-0000-4000-8000-0000000000a1");

    public static ControllerContext As(Guid user, params string[] rights) => As(user, null, rights);

    public static ControllerContext As(IChangePublisher publisher, params string[] rights) =>
        As(Caller, publisher, rights);

    private static ControllerContext As(Guid user, IChangePublisher? publisher, string[] rights)
    {
        ServiceCollection services = new();
        services.AddSingleton<IPageTexts, PageTexts>();

        if (publisher is not null)
            services.AddSingleton(publisher);

        services.AddSingleton(
            new ClientInfo(
                new(user.ToString(), new HashSet<string>(rights)),
                new(Screen.Desktop, Input.Pointer, new HashSet<string>()),
                "en",
                "US"
            )
        );

        return new()
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider(),
            },
        };
    }

    public static ControllerContext As(params string[] rights) => As(Caller, rights);

    public static DashboardTableSettings Settings(string? rowLimit = null)
    {
        Mock<IConfigurationStore> config = new();
        config.Setup(c => c.GetValue(DashboardTableSettings.RowLimitKey)).Returns(rowLimit);

        return new(config.Object);
    }

    public static string[] Ids(NMDataTable? table) => [.. table!.Rows!.Select(row => row.Id)];

    public static string Cell(NMDataTable table, int row, string column) =>
        table.Rows![row].Cells[table.Columns!.ToList().FindIndex(c => c.Key == column)];

    public static string[] Column(NMDataTable? table, string column) =>
        [.. Enumerable.Range(0, table!.Rows!.Count).Select(row => Cell(table, row, column))];
}
