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
using Newtonsoft.Json.Linq;
using NoMercy.Database.Models.Media;

namespace NoMercy.Tests.MediaProcessing.Files.FileStreams;

/// <summary>
/// Rebuilds the old JSON columns from the stream rows and names every field that
/// differs. An absent list and an empty one count as equal: neither has a row.
/// </summary>
public static class VideoFileStreamParity
{
    public static List<string> Differences(
        VideoFile file,
        Metadata? metadata,
        IReadOnlyList<VideoFileStream> rows
    ) =>
        [
            .. Compare("Video", metadata?._video, InMetadata(rows, "video", Video)),
            .. Compare("Audio", metadata?._audio, InMetadata(rows, "audio", Audio)),
            .. Compare("Subtitles", metadata?._subtitles, InMetadata(rows, "subtitle", Subtitle)),
            .. Compare("Previews", metadata?._previews, Previews(rows)),
            .. Compare("Fonts", metadata?._fonts, InMetadata(rows, "font", FileFields)),
            .. Compare("FontsFile", metadata?._fonts_file, Single(rows, "fonts", FileFields)),
            .. Compare(
                "ChaptersFile",
                metadata?._chapters_file,
                Single(rows, "chapters", Chapters)
            ),
            .. Compare("Chapters", metadata?._chapters, InMetadata(rows, "chapter_marker", Marker)),
            .. Compare("File.Subtitles", file.Subtitles, InFile(rows, isSubtitle: true, Listed)),
            .. Compare("File.Track", file._tracks, InFile(rows, isSubtitle: false, Track)),
        ];

    private static IEnumerable<string> Compare(string column, string? stored, JToken rebuilt)
    {
        Dictionary<string, string> before = stored switch
        {
            null or "" => [],
            _ => Fields(JToken.Parse(stored)),
        };
        Dictionary<string, string> after = Fields(rebuilt);
        return before
            .Keys.Union(after.Keys)
            .Where(path => before.GetValueOrDefault(path) != after.GetValueOrDefault(path))
            .Select(path => $"{column} {path}");
    }

    private static Dictionary<string, string> Fields(JToken token) =>
        new[] { token }
            .OfType<JContainer>()
            .SelectMany(container => container.Descendants().OfType<JValue>())
            .ToDictionary(value => value.Path, value => value.ToString(Formatting.None));

    private static JArray InMetadata(
        IEnumerable<VideoFileStream> rows,
        string kind,
        Func<VideoFileStream, JObject> toJson
    ) =>
        [
            .. rows.Where(row => row.Kind == kind && row.MetadataPosition is not null)
                .OrderBy(row => row.MetadataPosition)
                .Select(toJson),
        ];

    private static JToken Single(
        IEnumerable<VideoFileStream> rows,
        string kind,
        Func<VideoFileStream, JObject> toJson
    ) => InMetadata(rows, kind, toJson).SingleOrDefault()?.DeepClone() ?? JValue.CreateNull();

    private static JArray InFile(
        IEnumerable<VideoFileStream> rows,
        bool isSubtitle,
        Func<VideoFileStream, JObject> toJson
    ) =>
        [
            .. rows.Where(row =>
                    row.VideoFilePosition is not null && row.Kind == "subtitle" == isSubtitle
                )
                .OrderBy(row => row.VideoFilePosition)
                .Select(toJson),
        ];

    private static JArray Previews(IReadOnlyList<VideoFileStream> rows)
    {
        JArray previews = InMetadata(rows, "sprite", row => Preview(row, "image"));
        JArray cues = InMetadata(rows, "thumbnails", row => Preview(row, "time"));
        foreach ((JToken preview, JToken cue) in previews.Zip(cues))
            ((JObject)preview).Merge(cue);
        return previews;
    }

    private static JObject Preview(VideoFileStream row, string half) =>
        new()
        {
            ["width"] = row.Width,
            ["height"] = row.Height,
            [$"{half}_file_name"] = row.FileName,
            [$"{half}_file_hash"] = row.FileHash,
            [$"{half}_file_size"] = row.FileSize,
        };

    private static JObject FileFields(VideoFileStream row) =>
        new()
        {
            ["file_name"] = row.FileName,
            ["file_hash"] = row.FileHash,
            ["file_size"] = row.FileSize,
        };

    private static JObject Video(VideoFileStream row)
    {
        JObject video = FileFields(row);
        video["width"] = row.Width;
        video["height"] = row.Height;
        video["codec"] = row.Codec;
        video["bit_rate"] = row.BitRate;
        return video;
    }

    private static JObject Audio(VideoFileStream row)
    {
        JObject audio = FileFields(row);
        audio["language"] = row.Language;
        audio["codec"] = row.Codec;
        audio["bit_rate"] = row.BitRate;
        audio["channels"] = row.Channels;
        audio["channel_layout"] = row.ChannelLayout;
        audio["sample_rate"] = row.SampleRate;
        return audio;
    }

    private static JObject Subtitle(VideoFileStream row)
    {
        JObject subtitle = FileFields(row);
        subtitle["language"] = row.Language;
        subtitle["codec"] = row.Codec;
        subtitle["type"] = row.Type;
        return subtitle;
    }

    private static JObject Chapters(VideoFileStream row)
    {
        JObject chapters = FileFields(row);
        AddWhenPresent(chapters, "source", row.Source);
        return chapters;
    }

    private static JObject Marker(VideoFileStream row) =>
        new()
        {
            ["id"] = row.Number,
            ["start_time"] = row.StartTime,
            ["end_time"] = row.EndTime,
            ["title"] = row.Title,
        };

    private static JObject Listed(VideoFileStream row)
    {
        JObject subtitle = new()
        {
            ["language"] = row.Language,
            ["type"] = row.Type,
            ["ext"] = row.Ext,
        };
        if (row.Number is not null)
            subtitle["index"] = row.Number;
        return subtitle;
    }

    private static JObject Track(VideoFileStream row)
    {
        JObject track = new() { ["file"] = row.FileName, ["kind"] = row.Kind };
        AddWhenPresent(track, "label", row.Label);
        AddWhenPresent(track, "language", row.Language);
        AddWhenPresent(track, "ext", row.Ext);
        return track;
    }

    private static void AddWhenPresent(JObject target, string key, string? value)
    {
        if (value is not null)
            target[key] = value;
    }
}
