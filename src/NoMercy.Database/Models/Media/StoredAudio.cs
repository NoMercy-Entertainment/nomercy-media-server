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

/// <summary>A sound entry as the column holds it: what every reader gets, plus the facts for the offer.</summary>
public sealed class StoredAudio : IAudio
{
    [JsonProperty("facts", NullValueHandling = NullValueHandling.Ignore)]
    public SoundFacts? Facts { get; set; }
}
