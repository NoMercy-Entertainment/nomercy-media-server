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

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>The first piece of a rendition playlist, and the init section that fMP4 pieces need.</summary>
public sealed record HlsFirstPieces(string? Init, string? Segment)
{
    private const string MapTag = "#EXT-X-MAP:";
    private const string UriStart = "URI=\"";

    public static HlsFirstPieces Read(string playlist)
    {
        string[] lines = playlist.Split('\n', StringSplitOptions.TrimEntries);
        return new(
            lines
                .Where(line => line.StartsWith(MapTag, StringComparison.Ordinal))
                .Select(ReadUri)
                .FirstOrDefault(uri => uri is not null),
            Array.Find(lines, line => line is not ("" or ['#', ..]))
        );
    }

    private static string? ReadUri(string line)
    {
        int start = line.IndexOf(UriStart, StringComparison.Ordinal);
        if (start < 0)
            return null;

        start += UriStart.Length;
        int end = line.IndexOf('"', start);
        return end > start ? line[start..end] : null;
    }
}
