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
using NoMercy.Tests.Setup.Infrastructure;

namespace NoMercy.Tests.Setup.Server;

[Collection(ProcessWideSetupStateCollection.Name)]
public sealed class ToolFolderTests
{
    [Fact]
    public void DependenciesPath_OnAnInstallerDeployment_StaysInTheAccountsOwnDataFolder()
    {
        string? original = Environment.GetEnvironmentVariable("NOMERCY_INSTALL_DIR");
        string installDir = Path.Combine(Path.GetTempPath(), "nm-made-up-install-folder");
        try
        {
            Environment.SetEnvironmentVariable("NOMERCY_INSTALL_DIR", installDir);

            Assert.Equal(AppFiles.BinariesPath, AppFiles.DependenciesPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("NOMERCY_INSTALL_DIR", original);
        }
    }

    [Fact]
    public void Installer_GrantsNoUserWriteAccessUnderTheProgramFolder()
    {
        string script = Installer();

        Assert.DoesNotContain("users-modify", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("users-full", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("everyone-", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Installer_ResetsTheAccessOlderVersionsGranted_WithoutFollowingLinks()
    {
        string line = Installer()
            .Split('\n')
            .Single(entry => entry.Contains("icacls.exe", StringComparison.Ordinal));

        Assert.Contains(@"{app}\binaries", line, StringComparison.Ordinal);
        Assert.Contains("/reset /T /C /L", line, StringComparison.Ordinal);
        Assert.Contains("runhidden", line, StringComparison.Ordinal);
    }

    private static string Installer()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !Directory.Exists(Path.Combine(folder, "src")))
            folder = Path.GetDirectoryName(folder);

        Assert.NotNull(folder);
        return File.ReadAllText(
            Path.Combine(folder, "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
    }
}
