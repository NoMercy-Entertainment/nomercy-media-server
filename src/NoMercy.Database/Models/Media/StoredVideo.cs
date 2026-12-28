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

    /// <summary>The URI line of this picture in the master playlist. Null when the master does not list it.</summary>
    [JsonProperty("variant_uri", NullValueHandling = NullValueHandling.Ignore)]
    public string? VariantUri { get; set; }

    /// <summary>The codec as the master playlist writes it, for example hvc1.2.4.L120.90.</summary>
    [JsonProperty("codec_tag", NullValueHandling = NullValueHandling.Ignore)]
    public string? CodecTag { get; set; }

    [JsonIgnore]
    public bool IsProbed => Container is not null;
}
