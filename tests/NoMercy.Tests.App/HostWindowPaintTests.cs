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
using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public class HostWindowPaintTests
{
    [Theory]
    [InlineData(WebViewBackground.HostWindowColor, 0x000000u)]
    [InlineData(WindowLayout.SignInBackground, 0x161616u)]
    [InlineData("#102030", 0x302010u)]
    public void ToColorRef_TurnsTheHexColorIntoTheWin32BgrValue(string hex, uint expected)
    {
        HostWindowPaint.ToColorRef(hex).Should().Be(expected);
    }

    [Theory]
    [InlineData(0x0014u, true)]
    [InlineData(0x000Fu, true)]
    [InlineData(0x0005u, false)]
    public void PaintsItself_TakesOnlyTheEraseAndPaintMessages(uint message, bool expected)
    {
        // InfiniFrame 0.62.1 paints these with the Windows theme brush: white in light mode.
        HostWindowPaint.PaintsItself(message).Should().Be(expected);
    }

    [Theory]
    [InlineData(3, "InfiniFrame", true)]
    [InlineData(3, "Chrome_WidgetWin_0", false)]
    [InlineData(5, "InfiniFrame", false)]
    public void AttachesAt_OnlyTheCreationOfInfiniFramesOwnWindow(
        int hookCode,
        string windowClass,
        bool expected
    )
    {
        // InfiniFrame's constructor shows and paints its window before OnWindowCreated runs.
        HostWindowPaint.AttachesAt(hookCode, windowClass).Should().Be(expected);
    }
}
