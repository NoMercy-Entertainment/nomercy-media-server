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

using NoMercy.MediaProcessing.Jobs.MediaJobs;

namespace NoMercy.Tests.MediaProcessing.Jobs;

[Trait("Category", "Unit")]
public class SpecialSeedPaletteTests
{
    [Fact]
    public async Task A_special_image_that_cannot_be_downloaded_leaves_an_empty_palette()
    {
        string palette = await SpecialSeedFetchJob.PaletteOrEmpty(() =>
            throw new HttpRequestException("Palette image download failed: /backdrop.jpg")
        );

        palette.Should().Be("{}");
    }

    [Fact]
    public async Task A_special_palette_that_downloads_is_kept()
    {
        string palette = await SpecialSeedFetchJob.PaletteOrEmpty(() =>
            Task.FromResult("{\"poster\":{}}")
        );

        palette.Should().Be("{\"poster\":{}}");
    }
}
