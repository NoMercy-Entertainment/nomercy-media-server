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

using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public class WebViewBackgroundTests
{
    [Fact]
    public void Resolve_ReturnsDarkOpaqueColor_OnWindows_WhenNoneIsSet()
    {
        string? result = WebViewBackground.Resolve(true, null);

        result.Should().Be("FF000000");
    }

    [Fact]
    public void Resolve_KeepsAnExistingValue()
    {
        string? result = WebViewBackground.Resolve(true, "FFFFFFFF");

        result.Should().BeNull();
    }

    [Fact]
    public void Resolve_ReturnsNull_OffWindows()
    {
        string? result = WebViewBackground.Resolve(false, null);

        result.Should().BeNull();
    }
}
