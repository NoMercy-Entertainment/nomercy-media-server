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
using System.Runtime.InteropServices;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Tests.NmSystem.SystemCalls;

public class BrowserLauncherTests
{
    private const string Url = "https://auth.example.test/device?user_code=ABCD-1234";

    private static Func<string, string?> EnvironmentWith(string? value) =>
        name =>
            name switch
            {
                BrowserLauncher.DisabledVariable => value,
                _ => null,
            };

    [Fact]
    public void DisabledVariable_IsTheDocumentedName()
    {
        BrowserLauncher.DisabledVariable.Should().Be("NOMERCY_NO_BROWSER");
    }

    [Fact]
    public void TestRun_HasTheBrowserSwitchedOff()
    {
        Environment
            .GetEnvironmentVariable(BrowserLauncher.DisabledVariable)
            .Should()
            .Be(BrowserLauncher.DisabledValue);
    }

    [Fact]
    public void Open_WithTheVariableSetToOne_StartsNoProcess()
    {
        List<ProcessStartInfo> started = [];

        BrowserLauncher.Open(Url, EnvironmentWith("1"), started.Add);

        started.Should().BeEmpty();
    }

    [Fact]
    public void Open_WithTheVariableUnset_StartsOneProcessForTheUrl()
    {
        List<ProcessStartInfo> started = [];

        BrowserLauncher.Open(Url, EnvironmentWith(null), started.Add);

        started.Should().ContainSingle();
        StartedUrl(started[0]).Should().Be(Url);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("")]
    [InlineData("true")]
    public void Open_WithAnyOtherValue_StillStartsOneProcess(string value)
    {
        List<ProcessStartInfo> started = [];

        BrowserLauncher.Open(Url, EnvironmentWith(value), started.Add);

        started.Should().ContainSingle();
    }

    // Windows hands the URL to the shell; Linux and macOS pass it to xdg-open and open.
    private static string StartedUrl(ProcessStartInfo startInfo)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            startInfo.UseShellExecute.Should().BeTrue();
            return startInfo.FileName;
        }

        startInfo.FileName.Should().Be(UnixOpener());
        return startInfo.Arguments;
    }

    private static string UnixOpener()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return "xdg-open";

        return "open";
    }
}
