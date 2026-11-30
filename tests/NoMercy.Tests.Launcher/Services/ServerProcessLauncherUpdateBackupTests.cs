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

using NoMercy.Launcher.Services;
using NoMercy.NmSystem.Information;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class ServerProcessLauncherUpdateBackupTests
{
    [Fact]
    public async Task ApplyUpdateAsync_BeforeTheNewServerHasStarted_KeepsTheOldBinary()
    {
        Directory.CreateDirectory(AppFiles.BinariesPath);
        await File.WriteAllTextAsync(AppFiles.ServerExePath, "old");
        await File.WriteAllTextAsync(AppFiles.ServerTempExePath, "new");

        await new ServerProcessLauncher().ApplyUpdateAsync();

        (await File.ReadAllTextAsync(AppFiles.ServerExePath)).Should().Be("new");
        File.Exists(AppFiles.ServerExePath + ".bak").Should().BeTrue();
        (await File.ReadAllTextAsync(AppFiles.ServerExePath + ".bak")).Should().Be("old");
    }
}
