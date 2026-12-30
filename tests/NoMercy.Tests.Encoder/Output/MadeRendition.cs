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

namespace NoMercy.Tests.Encoder.Output;

/// <summary>A made rendition on disk: an init piece, one six second piece and their playlist.</summary>
internal static class MadeRendition
{
    public static string Write(
        string root,
        string playlistKey,
        byte[] initPiece,
        int pieceBytes = 6000
    )
    {
        string playlist = Path.Combine(root, $"{playlistKey}.m3u8");
        string directory = Path.GetDirectoryName(playlist)!;
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "init.mp4"), initPiece);
        File.WriteAllBytes(Path.Combine(directory, "piece.m4s"), new byte[pieceBytes]);
        File.WriteAllText(
            playlist,
            "#EXTM3U\n#EXT-X-MAP:URI=\"init.mp4\"\n#EXTINF:6.0,\npiece.m4s\n"
        );

        return playlist;
    }
}
