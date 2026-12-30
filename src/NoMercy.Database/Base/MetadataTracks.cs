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
            _video != null
                ? JsonConvert
                    .DeserializeObject<List<IVideo>>(_video)
                    ?.Where(video => !video.IsSourceFile)
                    .ToList()
                : null;
        init => _video = JsonConvert.SerializeObject(value);
    }

    /// <summary>Every entry of the column with its facts. Never sent to a client as it is.</summary>
    [NotMapped]
    [JsonIgnore]
    public List<StoredVideo> StoredVideos
    {
        get => _video != null ? JsonConvert.DeserializeObject<List<StoredVideo>>(_video) ?? [] : [];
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
            _audio != null
                ? JsonConvert
                    .DeserializeObject<List<IAudio>>(_audio)
                    ?.Where(audio => !audio.IsSourceFile)
                    .ToList()
                : null;
        init => _audio = JsonConvert.SerializeObject(value);
    }

    /// <summary>Every entry of the column with its facts. Never sent to a client as it is.</summary>
    [NotMapped]
    [JsonIgnore]
    public List<StoredAudio> StoredAudios
    {
        get => _audio != null ? JsonConvert.DeserializeObject<List<StoredAudio>>(_audio) ?? [] : [];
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
            _subtitles != null ? JsonConvert.DeserializeObject<List<ISubtitle>>(_subtitles) : null;
        init => _subtitles = JsonConvert.SerializeObject(value);
    }
}
