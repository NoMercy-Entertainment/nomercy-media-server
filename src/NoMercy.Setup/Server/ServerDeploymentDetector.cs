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

using System.Globalization;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Setup.Server;

/// <summary>
/// Reads the same signals <see cref="Binaries.DownloadServerUpdate"/> uses to refuse a
/// binary swap, in the same order, so the answer here never disagrees with it.
/// </summary>
public static class ServerDeploymentDetector
{
    private const string InstallDirectoryVariable = "NOMERCY_INSTALL_DIR";

    public static ServerDeployment Detect(
        bool isContainer,
        string runningDirectory,
        Func<string, string?> getEnvironmentVariable
    )
    {
        if (isContainer)
            return ServerDeployment.Container;

        if (ServerUpdateStaging.IsPackageInstall(runningDirectory))
            return ServerDeployment.Package;

        if (!string.IsNullOrEmpty(getEnvironmentVariable(InstallDirectoryVariable)))
            return ServerDeployment.Installer;

        string? supervisor = getEnvironmentVariable(ServerRestartPlan.SupervisorVariable);

        if (string.IsNullOrEmpty(supervisor))
            return ServerDeployment.Cli;

        if (supervisor == ServerRestartPlan.LauncherSupervisor)
            return ServerDeployment.Launcher;

        return ServerDeployment.Unknown;
    }

    public static string Name(ServerDeployment deployment) =>
        deployment.ToString().ToLower(CultureInfo.InvariantCulture);
}
