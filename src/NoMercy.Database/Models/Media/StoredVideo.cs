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

namespace NoMercy.Database.Models.Media;

/// <summary>A video entry as the column holds it: what every reader gets, plus the facts for the offer.</summary>
public sealed class StoredVideo : IVideo
{
    [JsonProperty("facts", NullValueHandling = NullValueHandling.Ignore)]
    public VideoFacts? Facts { get; set; }

    /// <summary>The container by its name in the playback contract. Null when nothing was probed.</summary>
    [JsonProperty("container", NullValueHandling = NullValueHandling.Ignore)]
    public string? Container { get; set; }

    [JsonProperty("total_kbps", NullValueHandling = NullValueHandling.Ignore)]
    public int? TotalKbps { get; set; }
}
