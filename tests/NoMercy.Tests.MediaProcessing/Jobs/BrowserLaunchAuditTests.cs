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

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>
/// Every URL launch in src goes through BrowserLauncher, the one place the
/// NOMERCY_NO_BROWSER guard lives. A new site that starts the shell or xdg-open
/// on its own would open a tab on a developer's desktop during a test run.
/// </summary>
[Trait("Category", "Unit")]
public class BrowserLaunchAuditTests
{
    private static readonly string[] LaunchTokens =
    [
        "UseShellExecute=true",
        "\"xdg-open\"",
        "Process.Start(\"open\"",
    ];

    // Files that may start the shell, with the reason none of them opens a URL.
    private static readonly Dictionary<string, string> ShellUsers = new()
    {
        ["NoMercy.NmSystem/SystemCalls/BrowserLauncher.cs"] = "the helper itself",
        ["NoMercy.NmSystem/SystemCalls/Shell.cs"] =
            "generic executor, its UseShellExecute option is opt-in and no caller sets it",
        ["NoMercy.Launcher/Services/InstallerUpdater.cs"] =
            "starts the downloaded installer elevated, not a URL",
        ["NoMercy.Networking/Discovery/WindowsServerService.cs"] =
            "starts the installed Windows service elevated, not a URL",
    };

    [Fact]
    public void Source_NoFileOpensAUrlOutsideTheBrowserLauncher()
    {
        List<string> violations = [];

        foreach (string file in RepoPaths.SourceFiles())
        {
            string relative = Path.GetRelativePath(RepoPaths.Src, file).Replace('\\', '/');

            if (ShellUsers.ContainsKey(relative))
                continue;

            violations.AddRange(FindLaunches(File.ReadAllText(file), relative));
        }

        violations
            .Should()
            .BeEmpty(
                "a URL is opened with BrowserLauncher.Open, which NOMERCY_NO_BROWSER switches off"
            );
    }

    [Theory]
    [InlineData("Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });")]
    [InlineData("new ProcessStartInfo(url) { UseShellExecute   =   true }")]
    [InlineData("process.StartInfo.UseShellExecute = true;")]
    [InlineData("Process.Start(\"xdg-open\", url).Dispose();")]
    [InlineData("Process.Start( \"open\", url);")]
    public void Rule_FlagsALaunchThatSkipsTheBrowserLauncher(string source)
    {
        FindLaunches(source, "made-up.cs").Should().ContainSingle();
    }

    [Theory]
    [InlineData("BrowserLauncher.Open(url);")]
    [InlineData("new ProcessStartInfo(path) { UseShellExecute = false };")]
    [InlineData("Process.Start(\"kill\", [\"-STOP\", id]);")]
    public void Rule_PassesCodeThatLaunchesNothingThroughTheShell(string source)
    {
        FindLaunches(source, "made-up.cs").Should().BeEmpty();
    }

    [Fact]
    public void ShellUsers_EveryAllowedFileStillExists()
    {
        foreach (string relative in ShellUsers.Keys)
            File.Exists(Path.Combine(RepoPaths.Src, relative)).Should().BeTrue(relative);
    }

    private static List<string> FindLaunches(string source, string relative)
    {
        List<string> found = [];
        string[] lines = source.Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            string compact = lines[i].Replace(" ", string.Empty).Replace("\t", string.Empty);

            if (LaunchTokens.Any(token => compact.Contains(token, StringComparison.Ordinal)))
                found.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
        }

        return found;
    }
}
