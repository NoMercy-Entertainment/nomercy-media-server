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
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Drawers;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public class DrawerActionsTests
{
    private const string DrawerId = "/pages/dashboard/activity/About#about";

    [Fact]
    public void Open_NamesTheDrawerAsTarget_WithTheOpenKind()
    {
        UiAction action = DrawerActions.Open(DrawerId);

        action.Action.Kind.Should().Be(DrawerActions.OpenKind);
        action.Action.Target.Should().Be(DrawerId);
    }

    [Fact]
    public void Close_NamesTheDrawerAsTarget_WithTheCloseKind()
    {
        UiAction action = DrawerActions.Close(DrawerId);

        action.Action.Kind.Should().Be(DrawerActions.CloseKind);
        action.Action.Target.Should().Be(DrawerId);
    }

    [Fact]
    public void OpenAndClose_HaveDifferentKinds()
    {
        DrawerActions.OpenKind.Should().NotBe(DrawerActions.CloseKind);
        DrawerActions.Open(DrawerId).Id.Should().NotBe(DrawerActions.Close(DrawerId).Id);
    }

    [Fact]
    public void IdOf_ActivityAboutDrawer_IsTheIdTheEngineGivesTheSlotsTopComponent()
    {
        string id = DrawerActions.IdOf<ActivityPageController>(
            nameof(ActivityPageController.About),
            ActivityPageController.AboutName
        );

        id.Should().Be(DrawerId);
    }
}
