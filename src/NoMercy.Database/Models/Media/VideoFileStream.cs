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

using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace NoMercy.Database.Models.Media;

/// <summary>
/// One stream, sidecar file or chapter marker of a <see cref="VideoFile"/>. It holds
/// what the JSON columns of <see cref="Metadata"/> and <see cref="VideoFile"/> hold.
/// </summary>
[PrimaryKey(nameof(Id))]
[Index(nameof(VideoFileId), nameof(Kind))]
public class VideoFileStream
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public Ulid Id { get; set; } = Ulid.NewUlid();

    [JsonProperty("video_file_id")]
    public Ulid VideoFileId { get; set; }

    /// <summary>A <see cref="VideoFileStreamKind"/>, or the kind a scanned track names.</summary>
    [JsonProperty("kind")]
    public string Kind { get; set; } = string.Empty;

    /// <summary>The place in the metadata list of this kind; null when metadata does not list it.</summary>
    [JsonProperty("metadata_position")]
    public int? MetadataPosition { get; set; }

    /// <summary>The place in the subtitle or track list of the file; null when that does not list it.</summary>
    [JsonProperty("video_file_position")]
    public int? VideoFilePosition { get; set; }

    /// <summary>The number the item itself carries: a chapter id or a subtitle index.</summary>
    [JsonProperty("number")]
    public int? Number { get; set; }

    [JsonProperty("language")]
    public string? Language { get; set; }

    [JsonProperty("label")]
    public string? Label { get; set; }

    [JsonProperty("type")]
    public string? Type { get; set; }

    [JsonProperty("ext")]
    public string? Ext { get; set; }

    [JsonProperty("codec")]
    public string? Codec { get; set; }

    [JsonProperty("file_name")]
    public string? FileName { get; set; }

    [JsonProperty("file_hash")]
    public string? FileHash { get; set; }

    [JsonProperty("file_size")]
    public long? FileSize { get; set; }

    [JsonProperty("width")]
    public int? Width { get; set; }

    [JsonProperty("height")]
    public int? Height { get; set; }

    [JsonProperty("bit_rate")]
    public long? BitRate { get; set; }

    [JsonProperty("channels")]
    public long? Channels { get; set; }

    [JsonProperty("channel_layout")]
    public string? ChannelLayout { get; set; }

    [JsonProperty("sample_rate")]
    public long? SampleRate { get; set; }

    /// <summary>Who wrote a chapter file, for example <see cref="IChapterFile.AnalysisSource"/>.</summary>
    [JsonProperty("source")]
    public string? Source { get; set; }

    [JsonProperty("title")]
    public string? Title { get; set; }

    [JsonProperty("start_time")]
    public int? StartTime { get; set; }

    [JsonProperty("end_time")]
    public int? EndTime { get; set; }
}
