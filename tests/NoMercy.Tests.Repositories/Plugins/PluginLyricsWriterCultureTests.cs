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

using System.Globalization;
using FluentAssertions;
using NoMercy.Data.Plugins;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Tests.Repositories.Plugins;

[Trait("Category", "Unit")]
public sealed class PluginLyricsWriterCultureTests
{
    [Theory]
    [InlineData("nl-NL")]
    [InlineData("fr-FR")]
    public void ValidateLines_StartBeforeTrack_RefusalKeepsPeriodDecimalUnderCommaCulture(
        string culture
    )
    {
        CultureInfo previousCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new(culture);

            string? refusal = PluginLyricsWriter.ValidateLines(
                [new PluginLyricLine("a", -1.5, null)],
                durationSeconds: 100
            );

            refusal.Should().Be("line 0 starts before the track (-1.5 s)");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("nl-NL")]
    [InlineData("fr-FR")]
    public void ValidateLines_StartAfterTrack_RefusalKeepsPeriodDecimalUnderCommaCulture(
        string culture
    )
    {
        CultureInfo previousCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new(culture);

            string? refusal = PluginLyricsWriter.ValidateLines(
                [new PluginLyricLine("a", 12.5, null)],
                durationSeconds: 10
            );

            refusal.Should().Be("line 0 starts after the track ends (12.5 s of 10 s)");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("nl-NL")]
    [InlineData("fr-FR")]
    public void ValidateLines_FirstWordFarFromLine_RefusalKeepsPeriodDecimalUnderCommaCulture(
        string culture
    )
    {
        CultureInfo previousCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new(culture);

            string? refusal = PluginLyricsWriter.ValidateLines(
                [new PluginLyricLine("a", 2.5, [new PluginLyricWord("a", 40.5, 41.5)])],
                durationSeconds: 100
            );

            refusal.Should().Be("line 0 starts at 2.5 s but its first word at 40.5 s");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
        }
    }
}
