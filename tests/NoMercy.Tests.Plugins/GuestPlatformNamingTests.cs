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

using System.Text.RegularExpressions;
using FluentAssertions;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// The server names no watch party: a plugin brings its own words, and the guest
/// platform speaks of a guest group. "Third-party" and "first-party" stay.
/// </summary>
[Trait("Category", "Unit")]
public static partial class GuestPlatformNamingTests
{
    [GeneratedRegex(
        @"(?<!third[- ]?|first[- ]?)party",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PartyWord();

    [Fact]
    public static void Source_NoFileNamesAParty()
    {
        List<string> violations = [];

        foreach (string file in RepoPaths.SourceFiles())
        {
            string[] lines = File.ReadAllLines(file);

            for (int index = 0; index < lines.Length; index++)
            {
                if (PartyWord().IsMatch(lines[index]))
                    violations.Add(
                        $"{Path.GetRelativePath(RepoPaths.Src, file)}:{index + 1}: {lines[index].Trim()}"
                    );
            }
        }

        string.Join('\n', violations)
            .Should()
            .BeEmpty("a watch party is one plugin; the server speaks of a guest group");
    }
}
