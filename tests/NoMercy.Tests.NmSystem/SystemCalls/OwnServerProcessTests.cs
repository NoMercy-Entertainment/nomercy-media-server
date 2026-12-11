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

using NoMercy.NmSystem.SystemCalls;
using Xunit;

namespace NoMercy.Tests.NmSystem.SystemCalls;

public sealed class OwnServerProcessTests
{
    [Theory]
    [InlineData("install/NoMercyMediaServer", true)]
    [InlineData("binaries/NoMercyMediaServer", true)]
    [InlineData("binaries/NoMercyMediaServer.bak", true)]
    [InlineData("other/NoMercyMediaServer", false)]
    [InlineData("binaries-other/NoMercyMediaServer", false)]
    [InlineData(null, true)]
    public void IsOwnExecutable_MatchesOnlyItsOwnFolders(string? relative, bool expected)
    {
        string root = Path.Combine(AppContext.BaseDirectory, "made-up-root");
        string? path = relative switch
        {
            null => null,
            _ => Path.Combine(root, relative),
        };

        bool own = OwnServerProcess.IsOwnExecutable(
            path,
            [Path.Combine(root, "install"), Path.Combine(root, "binaries")]
        );

        own.Should().Be(expected);
    }
}
