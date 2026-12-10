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

public class WebView2RuntimeTests
{
    private const string ClientKey = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    [Fact]
    public void FindVersion_ReadsThePvOfTheEdgeUpdateClientKey_FromTheFirstHiveThatHasIt()
    {
        List<string> asked = [];

        string? version = WebView2Runtime.FindVersion(
            (hive, subKey) =>
            {
                asked.Add(hive + "|" + subKey);
                return hive switch
                {
                    "HKCU" => "158.0.3650.58",
                    _ => null,
                };
            }
        );

        version.Should().Be("158.0.3650.58");
        asked.Should().Contain(a => a.StartsWith("HKLM|") && a.EndsWith(ClientKey));
        asked.Should().Contain(a => a.StartsWith("HKCU|") && a.EndsWith(ClientKey));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0.0.0.0")]
    public void FindVersion_TreatsAMissingEmptyOrZeroPvAsNotInstalled(string? pv)
    {
        WebView2Runtime.FindVersion((_, _) => pv).Should().BeNull();
    }

    [Fact]
    public void FindVersion_SkipsAZeroPvInOneHive_AndUsesTheNext()
    {
        string? version = WebView2Runtime.FindVersion(
            (hive, _) =>
                hive switch
                {
                    "HKLM" => "0.0.0.0",
                    _ => "120.0.6099.71",
                }
        );

        version.Should().Be("120.0.6099.71");
    }

    [Fact]
    public void BuildFailureMessage_NamesTheReason_AndTheDownloadLink()
    {
        string message = WebView2Runtime.BuildFailureMessage(
            "The WebView2 Runtime is not installed."
        );

        message.Should().Contain("The WebView2 Runtime is not installed.");
        message.Should().Contain(WebView2Runtime.DownloadUrl);
        WebView2Runtime.DownloadUrl.Should().StartWith("https://");
    }
}
