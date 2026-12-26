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
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardIntakeDataTests
{
    private static Mock<IIntakeWrites> Intake(string? dropFolder)
    {
        Mock<IIntakeWrites> intake = new();
        intake
            .Setup(i => i.State(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IntakeState(dropFolder, true));
        return intake;
    }

    [Fact]
    public async Task FolderForm_IntakeManageRight_PrefillsTheCurrentDropFolder()
    {
        IntakePageController page = new(Intake("/media/inbox").Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.IntakeManage),
        };

        NMContainer? form = await page.FolderForm();

        DashboardSlotReads
            .FieldValues(form)
            .Should()
            .Equal(new Dictionary<string, string> { ["path"] = "/media/inbox" });
    }

    [Fact]
    public async Task FolderForm_NoFolderSet_PrefillsABlankPath()
    {
        IntakePageController page = new(Intake(null).Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.IntakeManage),
        };

        NMContainer? form = await page.FolderForm();

        DashboardSlotReads
            .FieldValues(form)
            .Should()
            .Equal(new Dictionary<string, string> { ["path"] = string.Empty });
    }

    [Fact]
    public async Task FolderForm_NoIntakeManageRight_ReturnsNothing()
    {
        IntakePageController page = new(Intake("/media/inbox").Object)
        {
            ControllerContext = DashboardPages.As(),
        };

        (await page.FolderForm()).Should().BeNull();
    }

    [Fact]
    public void RotateTokenForm_IntakeManageRight_OffersTheTokenRequestWithoutFields()
    {
        IntakePageController page = new(Intake(null).Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.IntakeManage),
        };

        NMContainer? form = page.RotateTokenForm();

        DashboardSlotReads.FieldValues(form).Should().BeEmpty();
        DashboardSlotReads
            .Strings(form)
            .Should()
            .Contain("dashboard.intake.webhook_token")
            .And.Contain("/pages/dashboard/intake/token");
    }

    [Fact]
    public void RotateTokenForm_NoIntakeManageRight_ReturnsNothing()
    {
        IntakePageController page = new(Intake(null).Object)
        {
            ControllerContext = DashboardPages.As(),
        };

        page.RotateTokenForm().Should().BeNull();
    }
}
