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

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>Another file of the same film or episode, equally long.</summary>
public sealed record OfferFile
{
    [JsonProperty("file_id")]
    public required string FileId { get; init; }

    [JsonProperty("duration_seconds")]
    public required double DurationSeconds { get; init; }

    /// <summary>Where the subtitles, chapters and previews of this file are listed.</summary>
    [JsonProperty("tracks_url")]
    public required string TracksUrl { get; init; }
}
