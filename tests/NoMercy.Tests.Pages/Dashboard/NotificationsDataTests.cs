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
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class NotificationsDataTests
{
    private static readonly Guid Second = Guid.Parse("00000000-0000-4000-8000-0000000000b2");

    private static BudgetDatabase TwoUsers() =>
        new(movies: 0, shows: 0, extra: context =>
            context.Users.Add(
                new()
                {
                    Id = Second,
                    Name = "Second Viewer",
                    Email = "second@example.com",
                    Allowed = true,
                }
            )
        );

    private static NotificationsPageController Page(BudgetDatabase database) =>
        new(new AdminQueries(database), Mock.Of<INotificationWrites>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.NotificationsSend),
        };

    [Fact]
    public async Task Compose_TwoUsersExist_OffersEveryoneAndBothUsersAsRecipients()
    {
        using BudgetDatabase database = TwoUsers();

        NMContainer? form = await Page(database).Compose();

        List<string> words = DashboardSlotReads.Strings(form);
        words
            .Should()
            .Contain([
                "dashboard.notifications.everyone",
                "Made Up",
                "Second Viewer",
                BudgetDatabase.Caller.ToString(),
                Second.ToString(),
            ]);
    }

    [Fact]
    public async Task Compose_Always_OffersTheFourNoticeTypesAndTheFiveFields()
    {
        using BudgetDatabase database = TwoUsers();

        NMContainer? form = await Page(database).Compose();

        DashboardSlotReads
            .FieldValues(form)
            .Keys.Should()
            .BeEquivalentTo("user_id", "title", "body", "type", "route");
        DashboardSlotReads.Strings(form).Should().Contain(["info", "warning", "success", "error"]);
    }
}
