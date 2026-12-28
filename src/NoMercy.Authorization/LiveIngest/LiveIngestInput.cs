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

using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Authorization.LiveIngest;

/// <summary>A library file as ffmpeg and ffprobe read it: from the server's own loopback port, with a key.</summary>
/// <param name="Arguments">What the tool needs before the url.</param>
public sealed record LiveIngestInput(string Url, string[] Arguments)
{
    public const string KeyHeader = "X-NoMercy-Ingest-Key";

    public static int Port => RuntimeServerSettings.Current.InternalServerPort + 1;

    public static LiveIngestInput Make(string servedPath, string key) =>
        new(
            $"http://127.0.0.1:{Port}{servedPath.EncodePath()}",
            ["-headers", $"{KeyHeader}: {key}\r\n"]
        );
}
