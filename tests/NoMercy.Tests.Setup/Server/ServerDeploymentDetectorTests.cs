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

using NoMercy.Setup.Server;

namespace NoMercy.Tests.Setup.Server;

[Trait("Category", "Unit")]
public class ServerDeploymentDetectorTests
{
    private const string PlainDirectory = "/home/user/nomercy";

    private static Func<string, string?> Environment(string? installDir, string? supervisor) =>
        name =>
            name switch
            {
                "NOMERCY_INSTALL_DIR" => installDir,
                "NOMERCY_SUPERVISOR" => supervisor,
                _ => null,
            };

    [Fact]
    public void Detect_InAContainer_IsContainer()
    {
        ServerDeploymentDetector
            .Detect(true, PlainDirectory, Environment(null, null))
            .Should()
            .Be(ServerDeployment.Container);
    }

    [Fact]
    public void Detect_UnderOptNomercy_IsPackage()
    {
        ServerDeploymentDetector
            .Detect(false, "/opt/nomercy", Environment(null, null))
            .Should()
            .Be(ServerDeployment.Package);
    }

    [Fact]
    public void Detect_WithAnInstallDirectory_IsInstaller()
    {
        ServerDeploymentDetector
            .Detect(false, PlainDirectory, Environment("C:/Program Files/NoMercy", null))
            .Should()
            .Be(ServerDeployment.Installer);
    }

    [Fact]
    public void Detect_StartedByTheLauncher_IsLauncher()
    {
        ServerDeploymentDetector
            .Detect(false, PlainDirectory, Environment(null, "launcher"))
            .Should()
            .Be(ServerDeployment.Launcher);
    }

    [Fact]
    public void Detect_WithNoSignal_IsCli()
    {
        ServerDeploymentDetector
            .Detect(false, PlainDirectory, Environment(null, null))
            .Should()
            .Be(ServerDeployment.Cli);
    }

    [Fact]
    public void Detect_WithAnotherSupervisor_IsUnknown()
    {
        ServerDeploymentDetector
            .Detect(false, PlainDirectory, Environment(null, "something-else"))
            .Should()
            .Be(ServerDeployment.Unknown);
    }

    [Fact]
    public void Detect_LauncherStartedInstaller_IsInstaller()
    {
        ServerDeploymentDetector
            .Detect(false, PlainDirectory, Environment("C:/Program Files/NoMercy", "launcher"))
            .Should()
            .Be(ServerDeployment.Installer);
    }

    [Fact]
    public void Detect_ContainerBeatsEveryOtherSignal()
    {
        ServerDeploymentDetector
            .Detect(true, "/opt/nomercy", Environment("C:/Program Files/NoMercy", "launcher"))
            .Should()
            .Be(ServerDeployment.Container);
    }

    [Theory]
    [InlineData(ServerDeployment.Container, "container")]
    [InlineData(ServerDeployment.Package, "package")]
    [InlineData(ServerDeployment.Installer, "installer")]
    [InlineData(ServerDeployment.Launcher, "launcher")]
    [InlineData(ServerDeployment.Cli, "cli")]
    [InlineData(ServerDeployment.Unknown, "unknown")]
    public void Name_IsTheLowerCaseWireWord(ServerDeployment deployment, string expected)
    {
        ServerDeploymentDetector.Name(deployment).Should().Be(expected);
    }
}
