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

using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

// WebKitGTK keeps cookies in memory unless told otherwise, so the app forgot the sign-in
// made in its sign-in window and asked again (Linux desktop onboarding test, 2026-12-06).
public class LinuxCookieStoreTests
{
    private static readonly Dictionary<nint, nint[]> Tree = new()
    {
        [1] = [2],
        [2] = [3, 4],
        [3] = [],
        [4] = [5],
        [5] = [],
    };

    [Fact]
    public void FindsTheWebViewNestedInTheWindow()
    {
        nint found = LinuxCookieStore.FindWebView(1, w => Tree[w], w => w == 5);

        found.Should().Be(5);
    }

    [Fact]
    public void AWindowWithoutAWebView_FindsNothing()
    {
        nint found = LinuxCookieStore.FindWebView(1, w => Tree[w], _ => false);

        found.Should().Be(IntPtr.Zero);
    }

    [Fact]
    public void TheCookieFile_LivesInTheBrowserDataFolder_SoAnUpdateClearsItToo()
    {
        string browser = Path.Combine(Path.GetTempPath(), "nm-browser");

        LinuxCookieStore.CookieFile(browser).Should().Be(Path.Combine(browser, "cookies.sqlite"));
    }
}
