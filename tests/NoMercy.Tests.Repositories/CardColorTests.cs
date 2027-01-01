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
using Newtonsoft.Json;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using Xunit;

namespace NoMercy.Tests.Repositories;

// Oracle: pickPaletteHex of the KMP app and of app-web (packages/palette) with the
// defaults dark=40, light=120. The scaled rows are the ones their own tests pin.
public class CardColorTests
{
    [Theory]
    [InlineData(
        """{"darkVibrant":"#c01010","primary":"#1040a0","dominant":"#0D36A4"}""",
        "#0D36A4"
    )]
    [InlineData("""{"primary":"#505050","dominant":"#606060"}""", "#606060")]
    [InlineData("""{"dominant":"#C8B478"}""", "#857850")]
    [InlineData("""{"dominant":"#28201A"}""", "#322820")]
    [InlineData("""{"dominant":"#000000","primary":"#FFFFFF"}""", null)]
    [InlineData(
        """{"dominant":"#101010","primary":"#f0f0f0","darkVibrant":"#000000","lightMuted":"#3c5a78"}""",
        "#3c5a78"
    )]
    [InlineData("""{"darkVibrant":"#555"}""", "#555")]
    [InlineData("""{"darkVibrant":"rgb(80 90 100)"}""", "rgb(80 90 100)")]
    [InlineData("""{"darkVibrant":"","primary":"#505050"}""", "#505050")]
    [InlineData("{}", null)]
    public void Pick_MatchesTheApps(string paletteJson, string? expected)
    {
        PaletteColors? palette = JsonConvert.DeserializeObject<PaletteColors>(paletteJson);

        CardColor.Pick(palette).Should().Be(expected);
    }

    [Fact]
    public void Pick_WithoutPalette_IsNull()
    {
        CardColor.Pick(null).Should().BeNull();
    }
}
