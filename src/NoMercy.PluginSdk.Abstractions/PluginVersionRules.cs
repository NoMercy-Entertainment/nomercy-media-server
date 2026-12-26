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

using System.Diagnostics.CodeAnalysis;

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

        return (byNumbers != 0) switch
        {
            true => byNumbers,
            false => ComparePrerelease(leftParsed.Prerelease, rightParsed.Prerelease),
        };
    }

    /// <summary>The version to offer as an update, or null when the chosen channel has nothing newer.</summary>
    public static PluginVersionEntry? UpdateFor(
        PluginRepositoryEntry entry,
        string? installed,
        string channel
    )
    {
        PluginVersionEntry? newest = Newest(entry, channel);

        return IsNewer(newest?.Version, installed) switch
        {
            true => newest,
            false => null,
        };
    }

    public static bool IsNewer(string? candidate, string? installed) =>
        Parse(candidate) is not null
        && Parse(installed) is not null
        && Compare(candidate, installed) > 0;

    /// <summary>The numeric core of valid semver (1.1.0 for 1.1.0-beta.1); false if invalid.</summary>
    public static bool TryGetCore(string? text, [NotNullWhen(true)] out Version? core)
    {
        core = Parse(text)?.Core;

        return core is not null;
    }

    private sealed record ParsedVersion(Version Core, string[] Prerelease);

    private static ParsedVersion? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        string[] parts = text.Split('+');
        if (parts.Length > 2 || (parts.Length == 2 && !IsDotted(parts[1])))
            return null;

        string withoutBuild = parts[0];
        int dash = withoutBuild.IndexOf('-');
        string numbers = (dash < 0) switch
        {
            true => withoutBuild,
            false => withoutBuild[..dash],
        };

        if (!Version.TryParse(numbers, out Version? core))
            return null;

        if (dash < 0)
            return new(core, []);

        string prerelease = withoutBuild[(dash + 1)..];

        return IsDotted(prerelease) switch
        {
            true => new(core, prerelease.Split('.')),
            false => null,
        };
    }

    private static bool IsDotted(string text) =>
        text.Split('.').All(part => part.Length > 0 && part.All(IsIdentifierChar));

    private static bool IsIdentifierChar(char value) =>
        char.IsAsciiLetterOrDigit(value) || value == '-';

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
            return (left.Length != right.Length) switch
            {
                true => left.Length.CompareTo(right.Length),
                false => string.CompareOrdinal(left, right),
            };

        if (leftNumeric != rightNumeric)
            return leftNumeric switch
            {
                true => -1,
                false => 1,
            };

        return string.CompareOrdinal(left, right);
    }
}
