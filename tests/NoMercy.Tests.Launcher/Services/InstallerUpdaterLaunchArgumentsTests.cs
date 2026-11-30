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
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class InstallerUpdaterLaunchArgumentsTests
{
    [Fact]
    public async Task LaunchInstallerAsync_Always_AsksTheInstallerToStartTheServer()
    {
        string cacheDir = Path.Combine(
            AppContext.BaseDirectory,
            $"installer-cache-{Guid.NewGuid():N}"
        );
        try
        {
            MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(cacheDir);
            await File.WriteAllBytesAsync(
                Path.Combine(cacheDir, release.FileName),
                release.Installer
            );
            await using ScriptedManagementServer server = new(_ => (200, "{}"));
            using ServerConnection connection = new(server.PipeName);
            string? arguments = null;
            InstallerUpdater updater = release.CreateUpdater(
                connection,
                cacheDir,
                startInfo =>
                {
                    arguments = startInfo.Arguments;
                    return null;
                },
                () => { }
            );

            await updater.LaunchInstallerAsync(release.Version);

            arguments.Should().Contain("/LaunchAfterInstall=1");
            arguments.Should().NotContain("/LaunchAfterInstall=0");
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, true);
        }
    }
}
