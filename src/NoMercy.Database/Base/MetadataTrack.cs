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

public class MetadataTrack : Timestamps
{
    [Column("Video")]
    [StringLength(1024)]
    [JsonIgnore]
    // ReSharper disable once InconsistentNaming
    public string? _video { get; set; }

    [NotMapped]
    [JsonProperty("video", DefaultValueHandling = DefaultValueHandling.Ignore)]
    public IVideo? Video
    {
        get =>
            _video switch
            {
                not null => JsonConvert.DeserializeObject<IVideo>(_video),
                _ => null,
            };
        init =>
            _video = value switch
            {
                not null => JsonConvert.SerializeObject(
                    value,
                    Formatting.None,
                    new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore }
                ),
                _ => null,
            };
    }

    [Column("Audio")]
    [StringLength(1024)]
    [JsonIgnore]
    // ReSharper disable once InconsistentNaming
    public string? _audio { get; set; }

    [NotMapped]
    [JsonProperty("audio", DefaultValueHandling = DefaultValueHandling.Ignore)]
    public IAudio? Audio
    {
        get =>
            _audio switch
            {
                not null => JsonConvert.DeserializeObject<IAudio>(_audio),
                _ => null,
            };
        init =>
            _audio = value switch
            {
                not null => JsonConvert.SerializeObject(
                    value,
                    Formatting.None,
                    new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore }
                ),
                _ => null,
            };
    }

    [Column("Subtitles")]
    [StringLength(1024)]
    [JsonIgnore]
    // ReSharper disable once InconsistentNaming
    public string? _subtitle { get; set; }

    [NotMapped]
    [JsonProperty("subtitle", DefaultValueHandling = DefaultValueHandling.Ignore)]
    public ISubtitle? Subtitle
    {
        get =>
            _subtitle switch
            {
                not null => JsonConvert.DeserializeObject<ISubtitle>(_subtitle),
                _ => null,
            };
        init =>
            _subtitle = value switch
            {
                not null => JsonConvert.SerializeObject(
                    value,
                    Formatting.None,
                    new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore }
                ),
                _ => null,
            };
    }
}
