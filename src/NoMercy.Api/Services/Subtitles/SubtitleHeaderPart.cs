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

using Newtonsoft.Json;

namespace NoMercy.Api.Services.Subtitles;

public sealed record SubtitleHeaderPart
{
    [JsonProperty("contract")]
    public int Contract { get; init; } = 1;

    [JsonProperty("version")]
    public required string Version { get; init; }

    [JsonProperty("header")]
    public required string Header { get; init; }

    [JsonProperty("duration_ms")]
    public required long DurationMs { get; init; }

    [JsonProperty("events")]
    public required int Events { get; init; }

    [JsonProperty("skipped_lines")]
    public required int SkippedLines { get; init; }

    [JsonProperty("bytes")]
    public required long Bytes { get; init; }
}
