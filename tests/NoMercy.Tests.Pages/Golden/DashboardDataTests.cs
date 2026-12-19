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

using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Pages.Dashboard.Logs;
using NoMercy.Pages.Dashboard.PluginPages;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>Every dashboard page answers its whole page from the seeded dashboard database.</summary>
[Collection(SeededTests.Name)]
[Trait("Category", "Unit")]
public sealed class DashboardDataTests
{
    private static readonly BudgetDatabase Database = GoldenDatabases.Dashboard;

    internal static readonly GoldenCase[] Cases =
    [
        GoldenPages.Of<ActivityPageController>("dashboard", Database),
        GoldenPages.Of<ActivityPageController>("dashboard", Database, Screen.Tv),
        GoldenPages.Of<NoMercy.Pages.Dashboard.HomePageController>("dashboard", Database),
        GoldenPages.Of<SystemPageController>("dashboard", Database),
        GoldenPages.Of<StoragePageController>("dashboard", Database),
        GoldenPages.Of<StorageUsagePageController>("dashboard", Database),
        GoldenPages.Of<ConfigurationPageController>("dashboard", Database),
        GoldenPages.Of<JobsPageController>("dashboard", Database),
        GoldenPages.Of<LogsPageController>("dashboard", Database),
        GoldenPages.Of<BackupsPageController>("dashboard", Database),
        GoldenPages.Of<ReclaimPageController>("dashboard", Database),
        GoldenPages.Of<UsersPageController>("dashboard", Database),
        GoldenPages.Of<InboxPageController>("dashboard", Database),
        GoldenPages.Of<InboxDetailPageController>(
            "dashboard",
            Database,
            arguments: ("id", Ulid.Parse("01JZ00000000000000000000E1"))
        ),
        GoldenPages.Of<NoMercy.Pages.Dashboard.Admin.LibrariesPageController>(
            "dashboard",
            Database
        ),
        GoldenPages.Of<NoMercy.Pages.Dashboard.Admin.SpecialsPageController>("dashboard", Database),
        GoldenPages.Of<RecommendationListPageController>(
            "dashboard",
            Database,
            arguments: ("type", "movies")
        ),
        GoldenPages.Of<NotificationsPageController>("dashboard", Database),
        GoldenPages.Of<RipperPageController>("dashboard", Database),
        GoldenPages.Of<DevicesPageController>("dashboard", Database),
        GoldenPages.Of<ContentAnalysisPageController>("dashboard", Database),
        GoldenPages.Of<SpecialEditPageController>(
            "dashboard",
            Database,
            arguments: ("id", BudgetDatabase.FilmsId.ToString())
        ),
        GoldenPages.Of<IntakePageController>("dashboard", Database),
        GoldenPages.Of<SecurityPageController>("dashboard", Database),
        GoldenPages.Of<UserPermissionsPageController>(
            "dashboard",
            Database,
            arguments: ("userId", BudgetDatabase.Caller)
        ),
        GoldenPages.Of<RecommendationDiagnosticsPageController>("dashboard", Database),
        GoldenPages.Of<RecommendationDetailPageController>(
            "dashboard",
            Database,
            arguments:
            [
                ("type", "movie"),
                ("id", 11),
            ]
        ),
        GoldenPages.Of<NotificationDevicePageController>(
            "dashboard",
            Database,
            arguments: ("id", GoldenDatabases.PhoneId.ToString())
        ),
        GoldenPages.Of<PluginsPageController>("dashboard", Database),
        GoldenPages.Of<DeviceDetailPageController>(
            "dashboard",
            Database,
            arguments: ("deviceId", GoldenDatabases.PhoneId)
        ),
        GoldenPages.Of<PluginRepositoriesPageController>("dashboard", Database),
        GoldenPages.Of<DistributionPageController>("dashboard", Database),
        GoldenPages.Of<PluginLanDevicesPageController>("dashboard", Database),
        GoldenPages.Of<PluginCataloguePageController>("dashboard", Database),
        GoldenPages.Of<EncodingPageController>("dashboard", Database),
        GoldenPages.Of<EncoderProfilesPageController>("dashboard", Database),
        GoldenPages.Of<PluginUserDataPageController>("dashboard", Database),
        GoldenPages.Of<PluginQuotasPageController>("dashboard", Database),
        GoldenPages.Of<LiveSessionsPageController>("dashboard", Database),
        GoldenPages.Of<EncodingHistoryPageController>("dashboard", Database),
        GoldenPages.Of<IncompleteEncodesPageController>("dashboard", Database),
        GoldenPages.Of<HardwarePageController>("dashboard", Database),
    ];

    public static TheoryData<string> Names() => [.. Cases.Select(golden => golden.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_dashboard_page_answers_its_golden(string name) =>
        await GoldenAssert.Answers(Cases.Single(golden => golden.Name == name));
}
