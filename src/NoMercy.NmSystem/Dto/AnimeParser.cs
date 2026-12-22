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

namespace NoMercy.NmSystem.Dto;

public partial class AnimeParser
{
    private const string NamePattern =
        @"^\[([^\s\[\]]*?)\](?:[\s_\.]+)?([^\[\]]+?)(?:[\s_\.]+)?-?(?:[\s_\.]+)?(?:(?:S(\d+))?(?:[\s_.]+)?-?(?:[\s_.]+)E?([0-9\.]+)(?:v[0-9]+)?(?:[\s_\.]+)?([^\(\[\]\)]+?)?(?:[\s_\.]+)?)?(?:[\(\[](.*?)[\]\)])?(?:[\s_\.]+)?(?:\[([a-fA-F0-9]+)\])\.([a-zA-Z]+)$";

    [GeneratedRegex(NamePattern, RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NameRegex();

    /// <summary>
    /// This function parses video filenames to determine information about the series or movie they are a part of.
    /// </summary>
    /// <param name="filename">The filename to parse.</param>
    /// <returns>An object containing the following properties:
    /// - `Name`: The name of the series or movie.
    /// - `Season`: The season number.
    /// - `Episode`: The episode number.
    /// - `Title`: The title of the episode.
    /// - `ExtraInfo`: Extra information on the video, usually the quality.
    /// - `Checksum`: The official checksum of the video.
    /// - `Extension`: The extension of the video.
    /// - `Group`: The publishing group of the video, usually the fansubber.
    /// - `FileName`: The filename of the video.
    /// </returns>
    public static AnimeInfo ParseAnimeFilename(string filename)
    {
        Match match = NameRegex().Match(filename.Trim());
        if (!match.Success)
            return new() { FileName = filename };

        AnimeInfo info = new()
        {
            FileName = filename,
            Group = match.Groups[1].Value,
            Name = match.Groups[2].Value.Replace("_", " "),
            Season = OptionalNumber(match, 3),
            Episode = OptionalNumber(match, 4),
            Title = OptionalText(match, 5),
            ExtraInfo = OptionalText(match, 6),
            Checksum = OptionalText(match, 7),
            Extension = OptionalText(match, 8),
        };

        return info;
    }

    private static string? OptionalText(Match match, int groupIndex)
    {
        return match.Groups[groupIndex].Success switch
        {
            true => match.Groups[groupIndex].Value,
            false => null,
        };
    }

    private static int? OptionalNumber(Match match, int groupIndex)
    {
        return match.Groups[groupIndex].Success switch
        {
            true => int.Parse(match.Groups[groupIndex].Value),
            false => null,
        };
    }
}
