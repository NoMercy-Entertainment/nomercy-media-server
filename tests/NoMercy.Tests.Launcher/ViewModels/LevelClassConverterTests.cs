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
using Avalonia.Data.Converters;
using Avalonia.Media;
using NoMercy.Launcher.ViewModels;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

/// <summary>
/// REQUIREMENT: the log viewer colors/weights every row purely off the
/// server-supplied <c>level</c> (and, separately, its own <c>color</c> hex)
/// string — a case mismatch or an unrecognized level must fall back to the
/// neutral gray rather than throw or render invisible (white-on-white) text.
/// </summary>
public sealed class LevelClassConverterTests
{
    private static IBrush Convert(FuncValueConverter<string, IBrush> converter, string? level) =>
        (IBrush)converter.Convert(level, typeof(IBrush), null, CultureInfo.InvariantCulture)!;

    [Theory]
    [InlineData(["fatal", "fatal", true])]
    [InlineData(["FATAL", "fatal", true])]
    [InlineData(["debug", "verbose", false])]
    [InlineData(["information", "debug", false])]
    [InlineData([null, "debug", false])]
    public void LevelIsConverter_MatchesTheLevelNameIgnoringCase(
        string? level,
        string name,
        bool expected
    )
    {
        object? matches = LevelIsConverter.Instance.Convert(
            level,
            typeof(bool),
            name,
            CultureInfo.InvariantCulture
        );

        matches.Should().Be(expected);
    }

    [Theory]
    [InlineData(["fatal", FontWeight.Bold])]
    [InlineData(["error", FontWeight.Bold])]
    [InlineData(["ERROR", FontWeight.Bold])]
    [InlineData(["warning", FontWeight.Normal])]
    [InlineData(["information", FontWeight.Normal])]
    [InlineData([null, FontWeight.Normal])]
    public void LevelWeightConverter_ReturnsBoldOnlyForFatalOrError(
        string? level,
        FontWeight expected
    )
    {
        FontWeight weight = (FontWeight)
            LevelWeightConverter.Instance.Convert(
                level,
                typeof(FontWeight),
                null,
                CultureInfo.InvariantCulture
            )!;

        weight.Should().Be(expected);
    }

    [Fact]
    public void LogColorConverter_ValidHex_ParsesToMatchingBrush()
    {
        IBrush brush = Convert(LogColorConverter.Instance, "#FBBF24");

        ((SolidColorBrush)brush).Color.Should().Be(Color.Parse("#FBBF24"));
    }

    [Theory]
    [InlineData("#585b70")]
    [InlineData("#6c7086")]
    public void LogColorConverter_TooDarkOnATintedRow_ReturnsDefaultBrush(string colorHex)
    {
        IBrush brush = Convert(LogColorConverter.Instance, colorHex);

        ((SolidColorBrush)brush).Color.Should().Be(Color.Parse("#D1D5DB"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void LogColorConverter_NullOrEmpty_ReturnsDefaultBrush(string? colorHex)
    {
        IBrush brush = Convert(LogColorConverter.Instance, colorHex);

        ((SolidColorBrush)brush).Color.Should().Be(Color.Parse("#D1D5DB"));
    }

    [Fact]
    public void LogColorConverter_UnparsableColor_FallsBackToDefaultBrushInsteadOfThrowing()
    {
        IBrush brush = Convert(LogColorConverter.Instance, "not-a-color");

        ((SolidColorBrush)brush).Color.Should().Be(Color.Parse("#D1D5DB"));
    }
}
