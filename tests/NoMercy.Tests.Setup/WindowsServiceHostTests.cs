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

using CommandLine;
using NoMercy.Service;

namespace NoMercy.Tests.Setup;

public class WindowsServiceHostTests
{
    [Fact]
    public void StartupOptions_RunAsService_DefaultsToFalse()
    {
        StartupOptions options = new();
        Assert.False(options.RunAsService);
    }

    [Fact]
    public void StartupOptions_RunAsService_ParsedFromArgs()
    {
        ParserResult<StartupOptions> result = Parser.Default.ParseArguments<StartupOptions>([
            "--service",
        ]);

        StartupOptions? parsed = null;
        result.WithParsed(o => parsed = o);

        Assert.NotNull(parsed);
        Assert.True(parsed.RunAsService);
    }

    [Fact]
    public void StartupOptions_RunAsService_FalseWhenNotProvided()
    {
        ParserResult<StartupOptions> result = Parser.Default.ParseArguments<StartupOptions>([]);

        StartupOptions? parsed = null;
        result.WithParsed(o => parsed = o);

        Assert.NotNull(parsed);
        Assert.False(parsed.RunAsService);
    }

    [Fact]
    public void StartupOptions_RunAsService_CoexistsWithOtherFlags()
    {
        ParserResult<StartupOptions> result = Parser.Default.ParseArguments<StartupOptions>([
            "--service",
            "--dev",
        ]);

        StartupOptions? parsed = null;
        result.WithParsed(o => parsed = o);

        Assert.NotNull(parsed);
        Assert.True(parsed.RunAsService);
        Assert.True(parsed.Development);
    }

    [Fact]
    public void InstallerServiceBinPath_PassesServiceFlagAfterQuotedExePath()
    {
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        string createLine = iss.Split('\n')
            .Single(line => line.Contains("create NoMercyMediaServer", StringComparison.Ordinal));

        // sc.exe takes the binPath as one argument: "\"<exe>\" --service".
        // Inno doubles every literal quote inside a quoted parameter string.
        Assert.Contains(
            "binPath= \"\"\\\"\"{app}\\NoMercyMediaServer.exe\\\"\" --service\"\"",
            createLine,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void InstallerConfigsExistingServiceToServiceModeBeforeStart()
    {
        string[] lines = File.ReadAllLines(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        int create = Array.FindIndex(lines, l => l.Contains("create NoMercyMediaServer"));
        int config = Array.FindIndex(lines, l => l.Contains("config NoMercyMediaServer"));
        int start = Array.FindIndex(lines, l => l.Contains("start NoMercyMediaServer"));

        Assert.True(config >= 0, "an upgrade needs an sc config step for the existing service");
        Assert.True(create < config && config < start, "order must be create, config, start");
        Assert.Contains(
            "binPath= \"\"\\\"\"{app}\\NoMercyMediaServer.exe\\\"\" --service\"\"",
            lines[config],
            StringComparison.Ordinal
        );
        Assert.Contains("Tasks: installservice", lines[config], StringComparison.Ordinal);
        Assert.Contains("runhidden", lines[config], StringComparison.Ordinal);
    }

    [Fact]
    public void InstallerReadsTheDesktopUser_ThroughAFolderThatUserMayWrite()
    {
        // An elevated setup gives the desktop user read access only on {tmp}.
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        string function = iss[
            iss.IndexOf("function OriginalUserSid", StringComparison.Ordinal)..iss.IndexOf(
                "function WebView2Version",
                StringComparison.Ordinal
            )
        ];

        Assert.DoesNotContain(@"{tmp}\nomercy-user-sid.txt", function, StringComparison.Ordinal);
        Assert.Contains("/grant *S-1-5-4:(OI)(CI)M", function, StringComparison.Ordinal);
        Assert.Contains(@"{sys}\whoami.exe", function, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallerSkipsTheWebView2Setup_OnlyWhenTheRuntimeFileIsReallyThere()
    {
        // A registry version alone once said "installed" while WebView2 could not start (b023383f0),
        // and a setup run over a working runtime kept running while the app opened its sign-in window.
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        string usable = iss[
            iss.IndexOf("function WebView2Usable", StringComparison.Ordinal)..iss.IndexOf(
                "procedure CancelButtonClick",
                StringComparison.Ordinal
            )
        ];
        string proc = iss[
            iss.IndexOf("procedure InstallWebView2Runtime", StringComparison.Ordinal)..iss.IndexOf(
                "procedure CurStepChanged",
                StringComparison.Ordinal
            )
        ];

        Assert.Contains("msedgewebview2.exe", usable, StringComparison.Ordinal);
        Assert.Contains("FileExists", usable, StringComparison.Ordinal);
        Assert.Contains("if WebView2Usable then", proc, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallerWaitsUntilTheWebView2SetupHasExited_BeforeTheAppCanOpen()
    {
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        string proc = iss[
            iss.IndexOf("procedure InstallWebView2Runtime", StringComparison.Ordinal)..iss.IndexOf(
                "procedure CurStepChanged",
                StringComparison.Ordinal
            )
        ];

        Assert.Contains("WebView2SetupRunning", proc, StringComparison.Ordinal);
        Assert.DoesNotContain("not WebView2Installed", proc, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallerWebView2Setup_ShowsMovingProgressAndSaysWhatItIsDoing()
    {
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        string runSection = iss[
            iss.IndexOf("[Run]", StringComparison.Ordinal)..iss.IndexOf(
                "[UninstallRun]",
                StringComparison.Ordinal
            )
        ];

        Assert.DoesNotContain(
            "MicrosoftEdgeWebview2Setup.exe",
            runSection,
            StringComparison.Ordinal
        );
        Assert.Contains("npbstMarquee", iss, StringComparison.Ordinal);
        Assert.Contains("WizardForm.StatusLabel.Caption", iss, StringComparison.Ordinal);
        Assert.Contains("WizardForm.FilenameLabel.Caption", iss, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallerWebView2Setup_DoesNotBlockTheWizardSoCancelWorks()
    {
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        string proc = iss[
            iss.IndexOf("procedure InstallWebView2Runtime", StringComparison.Ordinal)..iss.IndexOf(
                "procedure CurStepChanged",
                StringComparison.Ordinal
            )
        ];

        Assert.DoesNotContain("ewWaitUntilTerminated", proc, StringComparison.Ordinal);
        Assert.Contains("ewNoWait", proc, StringComparison.Ordinal);
        Assert.Contains("CancelButtonClick", iss, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallerFinishPage_OffersToStartTheServerPreChecked()
    {
        string[] lines = File.ReadAllLines(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        string[] entries = lines
            .Where(l =>
                l.StartsWith("Filename:", StringComparison.Ordinal)
                && l.Contains("postinstall", StringComparison.Ordinal)
            )
            .ToArray();

        Assert.Equal(3, entries.Length);
        Assert.All(
            entries,
            l =>
            {
                Assert.Contains("skipifsilent", l);
                Assert.DoesNotContain("unchecked", l);
            }
        );

        string service = entries.Single(l => l.Contains("Check: ShouldOfferServiceStart"));
        Assert.Contains("start NoMercyMediaServer", service);
        Assert.Contains("Description: \"Start the NoMercy MediaServer service\"", service);

        string start = entries.Single(l => l.Contains("Check: ShouldOfferLauncherStart"));
        Assert.Contains("NoMercyLauncher.exe", start);
        Assert.Contains("Description: \"Start NoMercy MediaServer\"", start);

        string open = entries.Single(l => l.Contains("Check: ShouldOfferLauncherOpen"));
        Assert.Contains("NoMercyLauncher.exe", open);
        Assert.Contains("Description: \"Open NoMercy MediaServer\"", open);
    }

    [Fact]
    public void InstallerFinishPage_LauncherIsOfferedWheneverNotLaunchedByTheUpdate()
    {
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );

        Assert.Contains(
            "function ShouldOfferLauncherStart: Boolean;\nbegin\n  Result := not LaunchAfterInstallParam and not ServiceExists;",
            iss.Replace("\r\n", "\n"),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "function ShouldOfferLauncherOpen: Boolean;\nbegin\n  Result := not LaunchAfterInstallParam and ServiceExists;",
            iss.Replace("\r\n", "\n"),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void InstallerSetup_RecordsWhetherTheServerWasRunningBeforeItReplacesFiles()
    {
        string iss = File.ReadAllText(
            Path.Combine(RepoRoot(), "src", "NoMercy.Service", "NoMercyMediaServer.iss")
        );
        int setup = iss.IndexOf("function InitializeSetup", StringComparison.Ordinal);

        Assert.True(setup >= 0, "InitializeSetup must record the running server");
        Assert.True(
            iss.IndexOf("ServerWasRunning :=", setup, StringComparison.Ordinal) > setup,
            "InitializeSetup must set ServerWasRunning"
        );
    }

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src", "NoMercy.Service")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new DirectoryNotFoundException("repository root not found");
    }
}
