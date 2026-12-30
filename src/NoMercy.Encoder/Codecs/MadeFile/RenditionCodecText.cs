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
using NoMercy.Storage;

namespace NoMercy.Encoder.Codecs.MadeFile;

/// <summary>Reads the CODECS text of a rendition from its init piece, or else its first piece.</summary>
public static partial class RenditionCodecText
{
    // The parameter sets and tables stand before the first frame, well inside this.
    // A byte-range rendition is one large file, so only its start is read.
    private const int PieceStartBytes = 512 * 1024;

    [GeneratedRegex(
        "^#EXT-X-MAP:(?:.*,)?URI=\"(?<uri>[^\"]+)\"",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex InitPieceUri();

    public static string? Read(IStorage storage, string directory, IReadOnlyList<string> playlist)
    {
        foreach (string rawLine in playlist)
        {
            string line = rawLine.Trim();
            Match initPiece = InitPieceUri().Match(line);
            if (initPiece.Success)
                return ReadInitPiece(
                    storage,
                    PathOf(storage, directory, initPiece.Groups["uri"].Value)
                );

            if (line.Length > 0 && !line.StartsWith('#'))
                return ReadFirstPiece(storage, PathOf(storage, directory, line));
        }

        return null;
    }

    private static string PathOf(IStorage storage, string directory, string name) =>
        directory.Length == 0 ? name : storage.CombinePath(directory, name);

    private static string? ReadInitPiece(IStorage storage, string path) =>
        storage.Exists(path) ? Mp4CodecText.Read(ReadStart(storage, path)) : null;

    private static string? ReadFirstPiece(IStorage storage, string path)
    {
        if (!path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || !storage.Exists(path))
            return null;

        return TransportStreamCodecText.Read(ReadStart(storage, path));
    }

    private static byte[] ReadStart(IStorage storage, string path)
    {
        byte[] start = new byte[PieceStartBytes];
        using Stream piece = storage.OpenRead(path);
        int read = piece.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);

        return start[..read];
    }
}
