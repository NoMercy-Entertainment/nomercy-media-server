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

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>
/// The one place that decides which catalog version is newest and whether it
/// is newer than what is installed. The catalog endpoint and the update notice
/// both read it, so they cannot disagree about "update available".
/// </summary>
public static class PluginVersionRules
{
    /// <summary>The newest version the owner's chosen channel lets through.</summary>
    public static PluginVersionEntry? Newest(PluginRepositoryEntry entry, string channel) =>
        entry
            .Versions.Where(version => PluginChannels.Offers(channel, version.Channel))
            .OrderByDescending(version => version.Version, Comparer<string?>.Create(Compare))
            .FirstOrDefault();

    /// <summary>
    /// Semver precedence: a prerelease sorts below its release and build metadata
    /// is ignored. A version that does not parse sorts below every one that does,
    /// so one malformed entry in someone else's index cannot take the catalog down.
    /// </summary>
    public static int Compare(string? left, string? right)
    {
        ParsedVersion? leftParsed = Parse(left);
        ParsedVersion? rightParsed = Parse(right);

        if (leftParsed is null || rightParsed is null)
            return (leftParsed is not null).CompareTo(rightParsed is not null);

        int byNumbers = leftParsed.Core.CompareTo(rightParsed.Core);

        return byNumbers != 0
            ? byNumbers
            : ComparePrerelease(leftParsed.Prerelease, rightParsed.Prerelease);
    }

    /// <summary>The version to offer as an update, or null when the chosen channel has nothing newer.</summary>
    public static PluginVersionEntry? UpdateFor(
        PluginRepositoryEntry entry,
        string? installed,
        string channel
    )
    {
        PluginVersionEntry? newest = Newest(entry, channel);

        return IsNewer(newest?.Version, installed) ? newest : null;
    }

    public static bool IsNewer(string? candidate, string? installed) =>
        Parse(candidate) is not null
        && Parse(installed) is not null
        && Compare(candidate, installed) > 0;

    private sealed record ParsedVersion(Version Core, string[] Prerelease);

    private static ParsedVersion? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        string withoutBuild = text.Split('+')[0];
        int dash = withoutBuild.IndexOf('-');
        string numbers = dash < 0 ? withoutBuild : withoutBuild[..dash];

        if (!Version.TryParse(numbers, out Version? core))
            return null;

        return new(core, dash < 0 ? [] : withoutBuild[(dash + 1)..].Split('.'));
    }

    private static int ComparePrerelease(string[] left, string[] right)
    {
        if (left.Length == 0 || right.Length == 0)
            return right.Length.CompareTo(left.Length);

        for (int index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            int byIdentifier = CompareIdentifier(left[index], right[index]);

            if (byIdentifier != 0)
                return byIdentifier;
        }

        return left.Length.CompareTo(right.Length);
    }

    // Numeric identifiers rank by value and below the alphanumeric ones.
    private static int CompareIdentifier(string left, string right)
    {
        bool leftNumeric = left.All(char.IsAsciiDigit);
        bool rightNumeric = right.All(char.IsAsciiDigit);

        if (leftNumeric && rightNumeric)
            return left.Length != right.Length
                ? left.Length.CompareTo(right.Length)
                : string.CompareOrdinal(left, right);

        if (leftNumeric != rightNumeric)
            return leftNumeric ? -1 : 1;

        return string.CompareOrdinal(left, right);
    }
}
