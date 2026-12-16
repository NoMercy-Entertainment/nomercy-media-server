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

using NoMercy.NmSystem.Testing;

namespace NoMercy.Tests.Pages.Golden;

internal static class GoldenAssert
{
    private const int ShuffleSeed = 7;

    /// <summary>The whole answer of the real page equals its golden file. NOMERCY_UPDATE_GOLDEN=1 writes the file again.</summary>
    public static async Task Answers(GoldenCase golden)
    {
        string rendered = await RenderWithTheTestSeed(golden);
        string expected = await GoldenPages.Golden(golden, rendered);

        rendered.Should().Be(expected, $"the real page of {golden.Route} answers {golden.File}");
    }

    private static async Task<string> RenderWithTheTestSeed(GoldenCase golden)
    {
        RandomSeed.Value = ShuffleSeed;
        try
        {
            return await GoldenPages.Render(golden);
        }
        finally
        {
            RandomSeed.Value = null;
        }
    }
}
