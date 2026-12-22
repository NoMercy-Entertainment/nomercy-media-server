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
        get => MetadataJson.Read<IVideo>(_video);
        init => _video = MetadataJson.Write(value);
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
        get => MetadataJson.Read<IAudio>(_audio);
        init => _audio = MetadataJson.Write(value);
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
        get => MetadataJson.Read<ISubtitle>(_subtitle);
        init => _subtitle = MetadataJson.Write(value);
    }
}
