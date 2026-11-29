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
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Views;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class ActiveSessionDialogTests
{
    [Fact]
    public void Describe_ActiveEncodes_SaysOnceThatTheyResume()
    {
        string text = ActiveSessionDialog.Describe(new() { ActiveStreams = 2, ActiveEncodes = 1 });

        text.Split("resume").Should().HaveCount(2);
    }

    [Theory]
    [InlineData("WaitButton", "Wait — I'll update later")]
    [InlineData("InterruptButton", "Interrupt & update now")]
    public void Buttons_HaveSentenceCaseCaptions(string name, string caption)
    {
        XDocument view = XDocument.Load(
            RepoPaths.At("src", "NoMercy.Launcher", "Views", "ActiveSessionDialog.axaml")
        );

        XElement button = view.Descendants()
            .Single(element =>
                element.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == name)
            );

        button.Attribute("Content")!.Value.Should().Be(caption);
    }
}
