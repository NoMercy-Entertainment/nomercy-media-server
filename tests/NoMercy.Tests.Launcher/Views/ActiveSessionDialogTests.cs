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
    [Theory]
    [InlineData(1, 0, "1 active stream. Updating now stops playback.")]
    [InlineData(2, 0, "2 active streams. Updating now stops playback.")]
    [InlineData(0, 1, "1 active encode.")]
    [InlineData(0, 3, "3 active encodes.")]
    [InlineData(1, 1, "1 active stream. Updating now stops playback.\n1 active encode.")]
    public void Describe_SaysWhatIsActive(int streams, int encodes, string expected)
    {
        ActiveSessionDialog
            .Describe(new() { ActiveStreams = streams, ActiveEncodes = encodes })
            .Should()
            .Be(expected);
    }

    [Theory]
    [InlineData("WaitButton", "Update later")]
    [InlineData("InterruptButton", "Update now")]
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
