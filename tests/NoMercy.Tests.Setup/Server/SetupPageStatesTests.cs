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

using System.Reflection;
using NoMercy.Setup.Server;

namespace NoMercy.Tests.Setup.Server;

/// <summary>
/// The setup page in each state it can show: it works offline, never shows a label
/// without its value, and a failed setup always marks a step and stops the timer.
/// </summary>
[Trait("Category", "Unit")]
public sealed class SetupPageStatesTests
{
    private static string LoadResource(string filename)
    {
        Assembly assembly = typeof(SetupEndpoints).Assembly;
        using Stream? stream = assembly.GetManifestResourceStream(
            $"NoMercy.Setup.Resources.{filename}"
        );
        Assert.NotNull(stream);
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Page_LoadsNothingFromOutsideTheServer()
    {
        string html = LoadResource("setup.html");
        string css = LoadResource("setup.css");

        Assert.DoesNotContain("fonts.bunny.net", html);
        Assert.DoesNotContain("@import", css);
    }

    [Fact]
    public void Page_WearsTheNoMercyViolet()
    {
        string css = LoadResource("setup.css").ToLowerInvariant();

        Assert.Contains("--nm-violet-9:       #6e56cf", css);
        Assert.Contains(".brand .mark-back { fill: var(--nm-violet-9); }", css);
        Assert.Contains(".btn-primary { background: var(--nm-violet-9);", css);
        Assert.DoesNotContain("#0bd8b6", css);
    }

    [Fact]
    public void CompleteStep_KeepsTheAddressLabelWithItsValue()
    {
        string html = LoadResource("setup.html");
        string js = LoadResource("setup.js");

        Assert.Contains("id=\"server-address\"", html);
        Assert.Contains("el(\"server-address\").classList.remove(\"qr-hidden\")", js);
    }

    [Fact]
    public void BootStages_AreListedOnThePageFromTheServersOwnList()
    {
        string html = LoadResource("setup.html");
        string js = LoadResource("setup.js");

        Assert.Contains("id=\"boot-steps\"", html);
        Assert.Contains("fetch(\"/setup/boot\")", js);
        Assert.Contains("renderBootSteps(", js);
        Assert.DoesNotContain("Waiting for the previous server to stop", html + js);
    }

    [Fact]
    public void RoundMarks_AreDrawnAtTheCenterNotTypedAsFontGlyphs()
    {
        string html = LoadResource("setup.html");
        string css = LoadResource("setup.css");

        Assert.DoesNotContain("content: \"\\2713\"", css);
        Assert.DoesNotContain("content: \"\\00D7\"", css);
        Assert.DoesNotContain("&#10003;", html);
        Assert.Matches(
            @"\.check-icon\s*\{[^}]*position:\s*relative",
            css
        );
        Assert.Contains("top: 50%; left: 50%", css);
    }

    [Fact]
    public void BootStages_ShowTheErrorOfAFailedStage()
    {
        string js = LoadResource("setup.js");
        int render = js.IndexOf("function renderBootSteps(", StringComparison.Ordinal);
        string body = js.Substring(render, 1800);

        Assert.Contains("data-state", body);
        Assert.Contains("step.detail", body);
        Assert.Contains("\"failed\"", body);
    }

    [Fact]
    public void FailedPhase_MarksAStepEvenWhenNoneWasRunning()
    {
        string js = LoadResource("setup.js");

        Assert.Contains("markFirstOpenStepFailed(rows)", js);
    }

    [Fact]
    public void Error_StopsTheTimer()
    {
        string js = LoadResource("setup.js");
        int errorBranch = js.IndexOf("} else if (data.error) {", StringComparison.Ordinal);
        int nextBranch = js.IndexOf("} else {", errorBranch, StringComparison.Ordinal);

        Assert.True(errorBranch >= 0, "setup.js has no error branch");
        Assert.Contains("stopTimer();", js[errorBranch..nextBranch]);
    }

    [Fact]
    public void RemoteAddressNotice_GivesNumberedSteps()
    {
        string html = LoadResource("setup.html");
        int notice = html.IndexOf("id=\"code-on-server\"", StringComparison.Ordinal);

        Assert.True(notice >= 0, "setup.html has no code-on-server notice");
        Assert.Contains("<ol", html[notice..]);
    }
}
