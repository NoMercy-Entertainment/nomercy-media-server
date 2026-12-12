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

using NoMercy.MediaProcessing.Segments;

namespace NoMercy.Tests.MediaProcessing.Segments;

[Trait("Category", "Unit")]
public class StoredDurationTests
{
    [Theory]
    [InlineData("23:45", 1425)]
    [InlineData("01:30:12", 5412)]
    public void Seconds_AStoredLength_IsReadInSeconds(string stored, double expected) =>
        StoredDuration.Seconds(stored).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("45")]
    [InlineData("ab:cd")]
    public void Seconds_UnreadableText_IsNull(string? stored) =>
        StoredDuration.Seconds(stored).Should().BeNull();
}
