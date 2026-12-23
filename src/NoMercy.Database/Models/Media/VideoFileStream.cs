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
    public Ulid Id { get; set; } = Ulid.NewUlid();

    public Ulid VideoFileId { get; set; }

    /// <summary>A <see cref="VideoFileStreamKind"/>, or the kind a scanned track names.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The place in the metadata list of this kind; null when metadata does not list it.</summary>
    public int? MetadataPosition { get; set; }

    /// <summary>The place in the subtitle or track list of the file; null when that does not list it.</summary>
    public int? VideoFilePosition { get; set; }

    /// <summary>The number the item itself carries: a chapter id or a subtitle index.</summary>
    public int? Number { get; set; }

    public string? Language { get; set; }

    public string? Label { get; set; }

    public string? Type { get; set; }

    public string? Ext { get; set; }

    public string? Codec { get; set; }

    public string? FileName { get; set; }

    public string? FileHash { get; set; }

    public long? FileSize { get; set; }

    public int? Width { get; set; }

    public int? Height { get; set; }

    public long? BitRate { get; set; }

    public long? Channels { get; set; }

    public string? ChannelLayout { get; set; }

    public long? SampleRate { get; set; }

    /// <summary>Who wrote a chapter file, for example <see cref="IChapterFile.AnalysisSource"/>.</summary>
    public string? Source { get; set; }

    public string? Title { get; set; }

    public int? StartTime { get; set; }

    public int? EndTime { get; set; }
}
