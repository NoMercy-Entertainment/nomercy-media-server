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

using System.Diagnostics;
using System.Runtime.Versioning;
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Networking;

[Trait("Category", "Unit")]
[SupportedOSPlatform("windows")]
public sealed class WindowsServerServiceTests
{
    private const string ServerExe = @"C:\Program Files\NoMercy MediaServer\NoMercyMediaServer.exe";
    private const string ServiceCommand = $"\"{ServerExe}\" --service";
    private const string DesktopUser = "S-1-5-21-1-2-3-1001";

    [Fact]
    public void Owns_TheServiceRunsThisServer_IsTrue()
    {
        WindowsServerService
            .OwnsServer(ServiceCommand, new(ServerExe), userHasOwnData: false)
            .Should()
            .BeTrue();
    }

    [Fact]
    public void Owns_NoServiceInstalled_IsFalse()
    {
        WindowsServerService
            .OwnsServer(serviceCommand: null, new(ServerExe), userHasOwnData: false)
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Owns_AnotherServerThanTheServiceRuns_IsFalse()
    {
        WindowsServerService
            .OwnsServer(
                ServiceCommand,
                new(@"D:/build/NoMercyMediaServer.exe"),
                userHasOwnData: false
            )
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Owns_TheUserKeepsTheirOwnServerData_IsFalse()
    {
        WindowsServerService
            .OwnsServer(ServiceCommand, new(ServerExe), userHasOwnData: true)
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Owns_ADevelopmentStart_IsFalse()
    {
        ProcessStartInfo server = new(ServerExe);
        server.ArgumentList.Add("--dev");

        WindowsServerService
            .OwnsServer(ServiceCommand, server, userHasOwnData: false)
            .Should()
            .BeFalse();
    }

    [Fact]
    public void StartInfo_NoDesktopUserIsSet_SavesTheUserAndRestartsTheService()
    {
        ProcessStartInfo start = WindowsServerService.CreateStartInfo(
            DesktopUser,
            savedUserSid: null
        );

        start.Verb.Should().Be("runas");
        start.UseShellExecute.Should().BeTrue();
        start.Arguments.Should().Contain("/v ManagementUserSid");
        start.Arguments.Should().Contain($"/d {DesktopUser} ");
        start
            .Arguments.IndexOf("stop NoMercyMediaServer", StringComparison.Ordinal)
            .Should()
            .BeInRange(
                start.Arguments.IndexOf(DesktopUser, StringComparison.Ordinal),
                start.Arguments.IndexOf("start NoMercyMediaServer", StringComparison.Ordinal)
            );
    }

    [Fact]
    public void StartInfo_ADesktopUserIsSet_OnlyStartsTheService()
    {
        ProcessStartInfo start = WindowsServerService.CreateStartInfo(
            DesktopUser,
            savedUserSid: "S-1-5-21-1-2-3-1002"
        );

        start.Arguments.Should().Contain("start NoMercyMediaServer");
        start.Arguments.Should().NotContain("stop NoMercyMediaServer");
        start.Arguments.Should().NotContain("ManagementUserSid");
    }
}
