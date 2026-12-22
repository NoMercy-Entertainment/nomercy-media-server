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
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Streams;

/// <summary>
/// Turns the JSON columns of a video file and its metadata into stream rows. A file
/// that both name becomes one row that remembers its place in each list.
/// </summary>
public static class VideoFileStreamMapper
{
    // An older or downloaded subtitle entry has no index, which differs from index 0.
    private sealed record StoredSubtitle(
        [property: JsonProperty("index")] int? Index,
        [property: JsonProperty("language")] string? Language,
        [property: JsonProperty("type")] string? Type,
        [property: JsonProperty("ext")] string? Ext
    );

    public static List<VideoFileStream> Map(VideoFile file, Metadata? metadata)
    {
        List<VideoFileStream> rows = [];
        if (metadata is not null)
            rows.AddRange(MetadataRows(metadata));

        AddSubtitles(rows, file.Subtitles);
        AddTracks(rows, file.Tracks);

        foreach (VideoFileStream row in rows)
            row.VideoFileId = file.Id;

        return rows;
    }

    private static IEnumerable<VideoFileStream> MetadataRows(Metadata metadata) =>
        [
            .. Rows(metadata.Video, VideoRow),
            .. Rows(metadata.Audio, AudioRow),
            .. Rows(metadata.Subtitles, SubtitleRow),
            .. Rows(metadata.Previews, SpriteRow),
            .. Rows(metadata.Previews, ThumbnailsRow),
            .. Rows(metadata.Fonts, font => FileRow(VideoFileStreamKind.Font, font)),
            .. Rows(OneOrNone(metadata.FontsFile), fontList =>
                FileRow(VideoFileStreamKind.FontList, fontList)
            ),
            .. Rows(OneOrNone(metadata.ChapterFile), ChapterFileRow),
            .. Rows(metadata.Chapters, ChapterMarkerRow),
        ];

    private static IEnumerable<VideoFileStream> Rows<TItem>(
        IEnumerable<TItem>? items,
        Func<TItem, VideoFileStream> toRow
    ) =>
        (items ?? []).Select(
            (item, position) =>
            {
                VideoFileStream row = toRow(item);
                row.MetadataPosition = position;
                return row;
            }
        );

    private static IEnumerable<TItem> OneOrNone<TItem>(TItem? item)
        where TItem : class
    {
        if (item is not null)
            yield return item;
    }

    private static VideoFileStream FileRow(string kind, IHash file) =>
        new()
        {
            Kind = kind,
            FileName = file.FileName,
            FileHash = file.FileHash,
            FileSize = file.FileSize,
        };

    private static VideoFileStream VideoRow(IVideo video)
    {
        VideoFileStream row = FileRow(VideoFileStreamKind.Video, video);
        row.Width = video.Width;
        row.Height = video.Height;
        row.Codec = video.Codec;
        row.BitRate = video.BitRate;
        return row;
    }

    private static VideoFileStream AudioRow(IAudio audio)
    {
        VideoFileStream row = FileRow(VideoFileStreamKind.Audio, audio);
        row.Language = audio.Language;
        row.Codec = audio.Codec;
        row.BitRate = audio.BitRate;
        row.Channels = audio.Channels;
        row.ChannelLayout = audio.ChannelLayout;
        row.SampleRate = audio.SampleRate;
        return row;
    }

    private static VideoFileStream SubtitleRow(ISubtitle subtitle)
    {
        VideoFileStream row = FileRow(VideoFileStreamKind.Subtitle, subtitle);
        row.Language = subtitle.Language;
        row.Codec = subtitle.Codec;
        row.Type = subtitle.Type;
        return row;
    }

    private static VideoFileStream SpriteRow(IPreview preview) =>
        new()
        {
            Kind = VideoFileStreamKind.Sprite,
            Width = preview.Width,
            Height = preview.Height,
            FileName = preview.ImageFileName,
            FileHash = preview.ImageFileHash,
            FileSize = preview.ImageFileSize,
        };

    private static VideoFileStream ThumbnailsRow(IPreview preview) =>
        new()
        {
            Kind = VideoFileStreamKind.Thumbnails,
            Width = preview.Width,
            Height = preview.Height,
            FileName = preview.TimeFileName,
            FileHash = preview.TimeFileHash,
            FileSize = preview.TimeFileSize,
        };

    private static VideoFileStream ChapterFileRow(IChapterFile chapterFile)
    {
        VideoFileStream row = FileRow(VideoFileStreamKind.ChapterFile, chapterFile);
        row.Source = chapterFile.Source;
        return row;
    }

    private static VideoFileStream ChapterMarkerRow(IChapter chapter) =>
        new()
        {
            Kind = VideoFileStreamKind.ChapterMarker,
            Number = chapter.Id,
            StartTime = chapter.StartTime,
            EndTime = chapter.EndTime,
            Title = chapter.Title,
        };

    private static void AddSubtitles(List<VideoFileStream> rows, string? subtitlesJson)
    {
        List<StoredSubtitle> subtitles = JsonConvert.DeserializeObject<List<StoredSubtitle>>(
            subtitlesJson ?? string.Empty
        ) ?? [];

        foreach ((int position, StoredSubtitle subtitle) in subtitles.Index())
            PlaceInFileList(
                rows,
                new()
                {
                    Kind = VideoFileStreamKind.Subtitle,
                    VideoFilePosition = position,
                    Number = subtitle.Index,
                    Language = subtitle.Language,
                    Type = subtitle.Type,
                    Ext = subtitle.Ext,
                },
                row =>
                    row.Language == subtitle.Language
                    && row.Type == subtitle.Type
                    && row.Codec == subtitle.Ext
            );
    }

    private static void AddTracks(List<VideoFileStream> rows, VideoTrack[] tracks)
    {
        foreach ((int position, VideoTrack track) in tracks.Index())
            PlaceInFileList(
                rows,
                new()
                {
                    Kind = track.Kind,
                    VideoFilePosition = position,
                    Language = track.Language,
                    Label = track.Label,
                    Ext = track.Ext,
                    FileName = track.File,
                },
                row => row.FileName == track.File
            );
    }

    private static void PlaceInFileList(
        List<VideoFileStream> rows,
        VideoFileStream listed,
        Func<VideoFileStream, bool> isSameFile
    )
    {
        VideoFileStream? known = rows.FirstOrDefault(row =>
            row.VideoFilePosition is null && row.Kind == listed.Kind && isSameFile(row)
        );
        if (known is null)
        {
            rows.Add(listed);
            return;
        }

        known.VideoFilePosition = listed.VideoFilePosition;
        known.Number = listed.Number;
        known.Language = listed.Language;
        known.Label = listed.Label;
        known.Ext = listed.Ext;
    }
}
