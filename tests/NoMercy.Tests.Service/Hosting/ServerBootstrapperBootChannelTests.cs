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

using NoMercy.Tests.Common;

namespace NoMercy.Tests.Service.Hosting;

[Trait("Category", "Unit")]
public sealed class ServerBootstrapperBootChannelTests
{
    private static string Source() =>
        File.ReadAllText(RepoPaths.At("src/NoMercy.Service/Hosting/ServerBootstrapper.cs"));

    [Fact]
    public void RunAsync_OpensTheBootChannelAfterThePreviousServerExits()
    {
        string source = Source();

        int wait = source.IndexOf(
            "ServerRestartPlan.WaitForPreviousServer()",
            StringComparison.Ordinal
        );
        int open = source.IndexOf(
            "BootChannel.StartProcessChannelAsync()",
            StringComparison.Ordinal
        );

        wait.Should().BeGreaterThan(0);
        open.Should().BeGreaterThan(wait);
    }

    [Fact]
    public void RunAsync_StartsRecordingLogLinesBeforeAnythingElse()
    {
        string source = Source();

        int attach = source.IndexOf("BootLogRing.Shared.Attach()", StringComparison.Ordinal);
        int wait = source.IndexOf(
            "ServerRestartPlan.WaitForPreviousServer()",
            StringComparison.Ordinal
        );

        attach.Should().BeGreaterThan(0);
        wait.Should().BeGreaterThan(attach);
    }
}
