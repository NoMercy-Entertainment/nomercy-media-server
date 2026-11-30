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

public sealed class ServerStatusAnnouncementTests
{
    [Fact]
    public void ServerStatus_IsAPoliteLiveRegion()
    {
        XElement status = XDocument
            .Load(RepoPaths.At("src", "NoMercy.Launcher", "Views", "ServerControlView.axaml"))
            .Descendants()
            .Single(e => e.Attribute("Text")?.Value == "{Binding ServerStatus}");

        ((string?)status.Attribute("AutomationProperties.LiveSetting")).Should().Be("Polite");
    }
}
