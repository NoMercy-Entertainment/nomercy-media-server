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
using NoMercy.Encoder.BuildingBlocks;
using NoMercy.Storage;

namespace NoMercy.Encoder.Output;

/// <summary>Takes the bandwidth and codecs of each version line of a main playlist from its files.</summary>
public partial class HlsMasterVersionRepair(IStorage storage)
{
    private readonly HlsVariantAnalyzer _analyzer = new(storage);

    [GeneratedRegex(
        "^#EXT-X-MEDIA:TYPE=AUDIO,.*?GROUP-ID=\"(?<group>[^\"]*)\".*?URI=\"(?<uri>[^\"]+)\"",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex SoundTrack();

    [GeneratedRegex(
        ",AUDIO=\"(?<group>[^\"]*)\"",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex SoundGroup();

    [GeneratedRegex(",AVERAGE-BANDWIDTH=[0-9]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AverageBandwidth();

    [GeneratedRegex("(?<=[:,])BANDWIDTH=[0-9]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PeakBandwidth();

    [GeneratedRegex(
        ",CODECS=\"(?<list>[^\"]*)\"",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex Codecs();

    /// <summary>Returns the same instance when no line changes, so a caller can skip the write.</summary>
    public string Repair(string directory, string master)
    {
        string[] lines = master.Split('\n');
        ILookup<string, string> tracks = lines
            .Select(line => SoundTrack().Match(line))
            .Where(match => match.Success)
            .ToLookup(match => match.Groups["group"].Value, match => match.Groups["uri"].Value);
        bool changed = false;

        for (int i = 0; i + 1 < lines.Length; i++)
        {
            if (
                !lines[i].StartsWith("#EXT-X-STREAM-INF:", StringComparison.Ordinal)
                || !lines[i].Contains("RESOLUTION=", StringComparison.Ordinal)
            )
                continue;

            VariantMetrics picture = Measure(directory, lines[i + 1].Trim());
            if (picture.PeakBandwidth == 0)
                continue;

            List<VariantMetrics> sound =
            [
                .. tracks[SoundGroup().Match(lines[i]).Groups["group"].Value]
                    .Select(uri => Measure(directory, uri))
                    .Where(track => track.PeakBandwidth > 0),
            ];
            string repaired = Rewrite(lines[i], picture, sound);
            changed |= repaired != lines[i];
            lines[i] = repaired;
        }

        return changed ? string.Join('\n', lines) : master;
    }

    private VariantMetrics Measure(string directory, string uri) =>
        _analyzer.Measure(storage.CombinePath(directory, uri));

    // A line gets no CODECS it did not have: a released player may then drop the version.
    // A list of one names the picture alone. An unknown codec keeps the list as it was.
    private static string Rewrite(
        string line,
        VariantMetrics picture,
        IReadOnlyCollection<VariantMetrics> sound
    )
    {
        Match listed = Codecs().Match(line);
        VariantMetrics version = HlsVersionLine.Of(
            picture,
            sound,
            listed.Groups["list"].Value.Contains(',')
        );
        string measured = PeakBandwidth()
            .Replace(
                AverageBandwidth().Replace(line, string.Empty),
                $"BANDWIDTH={version.PeakBandwidth},AVERAGE-BANDWIDTH={version.AverageBandwidth}"
            );

        return listed.Success && version.Codec is not null
            ? Codecs().Replace(measured, $",CODECS=\"{version.Codec}\"")
            : measured;
    }
}
