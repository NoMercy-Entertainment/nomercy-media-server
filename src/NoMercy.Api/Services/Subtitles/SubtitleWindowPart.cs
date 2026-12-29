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

public sealed record SubtitleWindowPart
{
    [JsonProperty("contract")]
    public int Contract { get; init; } = 1;

    [JsonProperty("version")]
    public required string Version { get; init; }

    [JsonProperty("from_ms")]
    public required long FromMs { get; init; }

    [JsonProperty("to_ms")]
    public required long ToMs { get; init; }

    [JsonProperty("more")]
    public required bool More { get; init; }

    [JsonProperty("over_cap")]
    public required bool OverCap { get; init; }

    [JsonProperty("events")]
    public required IReadOnlyList<SubtitleWindowEvent> Events { get; init; }
}
