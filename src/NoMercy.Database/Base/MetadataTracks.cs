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

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Newtonsoft.Json;

namespace NoMercy.Database;

public class MetadataTracks : Timestamps
{
    [Column("Video")]
    [StringLength(1024)]
    [JsonIgnore]
    // ReSharper disable once InconsistentNaming
    public string? _video { get; set; }

    [NotMapped]
    [JsonProperty("video")]
    public List<IVideo>? Video
    {
        get =>
            _video switch
            {
                not null => JsonConvert.DeserializeObject<List<IVideo>>(_video),
                _ => null,
            };
        init => _video = JsonConvert.SerializeObject(value);
    }

    [Column("Audio")]
    [StringLength(1024)]
    [JsonIgnore]
    // ReSharper disable once InconsistentNaming
    public string? _audio { get; set; }

    [NotMapped]
    [JsonProperty("audio")]
    public List<IAudio>? Audio
    {
        get =>
            _audio switch
            {
                not null => JsonConvert.DeserializeObject<List<IAudio>>(_audio),
                _ => null,
            };
        init => _audio = JsonConvert.SerializeObject(value);
    }

    [Column("Subtitles")]
    [StringLength(1024)]
    [JsonIgnore]
    // ReSharper disable once InconsistentNaming
    public string? _subtitles { get; set; }

    [NotMapped]
    [JsonProperty("subtitles")]
    public List<ISubtitle>? Subtitles
    {
        get =>
            _subtitles switch
            {
                not null => JsonConvert.DeserializeObject<List<ISubtitle>>(_subtitles),
                _ => null,
            };
        init => _subtitles = JsonConvert.SerializeObject(value);
    }
}
