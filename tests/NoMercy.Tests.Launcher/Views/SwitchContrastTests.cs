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

using System.Xml.Linq;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class SwitchContrastTests
{
    [Theory]
    [InlineData(
        "ToggleSwitch.launcher:checked /template/ Ellipse#SwitchKnobOn",
        "Fill",
        "{DynamicResource Nm-Accent-Fg-Brush}"
    )]
    [InlineData(
        "ToggleSwitch.launcher /template/ Border#OuterBorder",
        "BorderBrush",
        "{DynamicResource Nm-Gray-10-Brush}"
    )]
    [InlineData("ToggleSwitch.launcher /template/ Border#OuterBorder", "BorderThickness", "1")]
    public void LauncherSwitch_KnobAndOffTrackStandOut(
        string selector,
        string property,
        string value
    )
    {
        XElement style = XDocument
            .Load(RepoPaths.At("src", "NoMercy.Launcher", "Styles", "LauncherStyles.axaml"))
            .Descendants()
            .First(e =>
                (e.Attribute("Selector")?.Value.Split(',') ?? []).Any(s => s.Trim() == selector)
            );

        style
            .Elements()
            .Where(e => e.Attribute("Property")!.Value == property)
            .Select(e => e.Attribute("Value")!.Value)
            .Should()
            .Equal(value);
    }
}
