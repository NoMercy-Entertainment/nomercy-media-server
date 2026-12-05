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

using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.SystemCalls;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

[Collection("StartupManagerEnvironment")]
public sealed class StartupManagerTestRunTests
{
    [Fact]
    public void Initialize_InATestRun_WritesNoStartupEntry()
    {
        string configHome = Path.Combine(Path.GetTempPath(), $"nomercy-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(configHome);
        string? previous = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", configHome);
        try
        {
            Config.IsTest.Should().BeTrue();

            new StartupManager().Initialize();

            Directory.GetFileSystemEntries(configHome).Should().BeEmpty();
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", previous);
            Directory.Delete(configHome, true);
        }
    }
}
