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
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Testing;
using Xunit;

namespace NoMercy.Tests.NmSystem.Extensions;

public sealed class RandomizeSeedTests
{
    private static readonly int[] Numbers = [.. Enumerable.Range(1, 200)];

    [Fact]
    public void Randomize_WithTheTestSeed_GivesTheSameOrderEachTime()
    {
        RandomSeed.Value = 7;
        try
        {
            int[] first = [.. Numbers.Randomize()];
            int[] second = [.. Numbers.Randomize()];

            second.Should().Equal(first);
            first.Should().NotEqual(Numbers);
        }
        finally
        {
            RandomSeed.Value = null;
        }
    }

    [Theory]
    [InlineData("7", 7)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("seven", null)]
    public void Read_TakesOnlyANumber(string? text, int? expected) =>
        RandomSeed.Read(text).Should().Be(expected);
}
