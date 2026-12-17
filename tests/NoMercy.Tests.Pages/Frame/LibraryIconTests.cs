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

using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Frame;
using Xunit;

namespace NoMercy.Tests.Pages.Frame;

[Trait("Category", "Unit")]
public sealed class LibraryIconTests
{
    // The icon today's apps show for each video library type (the old menu route sends the same names).
    [Theory]
    [InlineData(MediaTypes.AnimeMediaType, "star")]
    [InlineData(MediaTypes.TvMediaType, "monitor")]
    [InlineData(MediaTypes.MovieMediaType, "movieClap")]
    public void A_video_library_gets_the_icon_of_its_type_in_the_frame_and_so_in_the_pills(
        string type,
        string icon
    )
    {
        FrameFacts facts = new(
            FrameViewer.User,
            false,
            [new("01LIBRARY", "A library", type, 1)],
            HasAnime: false,
            HasPlayableDisc: false,
            HasDiscDrive: false,
            DistributedEncoding: false,
            []
        );

        FrameEntry library = AppFrame
            .LibraryEntries(facts)
            .Single(entry => entry.Route == "/libraries/01LIBRARY");

        library.Icon.Should().Be(icon);
    }
}
