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

using System.Globalization;
using System.Text.RegularExpressions;
using ImageMagick;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Subtitles;
using NoMercy.NmSystem.Extensions;
using NoMercy.Storage;
using Logger = NoMercy.NmSystem.SystemCalls.Logger;

namespace NoMercy.MediaProcessing.Files;

public partial class FileManager
{
    private List<IVideo> GetVideoHashList(IStorage storage, string hostFolder)
    {
        List<IVideo> videos = [];

        if (!storage.Exists(hostFolder))
            return videos;

        // V3 encoder creates directories like video_1920x1080/ with .m3u8 playlist inside
        foreach (
            StorageEntry dir in storage
                .List(hostFolder, null, recursive: false)
                .Where(e => e.IsDirectory && storage.GetName(e.Path).StartsWith("video_"))
        )
        {
            string dirName = storage.GetName(dir.Path);
            Match match = VideoDirectoryRegex().Match(dirName);
            if (!match.Success)
                continue;

            int width = int.Parse(match.Groups["width"].Value);
            int height = int.Parse(match.Groups["height"].Value);

            // One directory listing serves both needs: locating the playlist and
            // summing the segment sizes. Over NFS each listing enumerates every
            // segment in the quality dir, so a second List here doubled the scan
            // cost per file for no new information.
            IReadOnlyList<StorageEntry> dirEntries = storage.List(dir.Path, null, recursive: false);

            StorageEntry? playlist = dirEntries.FirstOrDefault(e =>
                !e.IsDirectory
                && storage.GetName(e.Path).EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)
            );
            if (playlist is null)
                continue;

            string playlistPath = playlist.Path;
            long dirSize = dirEntries.Where(e => !e.IsDirectory).Sum(e => e.SizeBytes);

            videos.Add(
                new()
                {
                    Width = width,
                    Height = height,
                    FileName = $"/{storage.GetName(dir.Path)}/{storage.GetName(playlistPath)}",
                    FileHash = ComputeFileHash(storage, playlistPath),
                    FileSize = dirSize,
                }
            );
        }

        return videos;
    }

    private List<IAudio> GetAudioHashList(IStorage storage, string hostFolder)
    {
        List<IAudio> audioList = [];

        if (!storage.Exists(hostFolder))
            return audioList;

        // Encoder creates directories like audio_eng_aac/ with .m3u8 playlist inside
        foreach (
            StorageEntry dir in storage
                .List(hostFolder, null, recursive: false)
                .Where(e => e.IsDirectory && storage.GetName(e.Path).StartsWith("audio_"))
        )
        {
            string dirName = storage.GetName(dir.Path);
            Match match = AudioDirectoryRegex().Match(dirName);
            if (!match.Success)
                continue;

            string language = match.Groups["lang"].Value;
            // Old-naming dirs (`audio_jpn`) carry no codec token — default to aac,
            // the group the master's video stream references (AUDIO="audio_aac").
            string codec = match.Groups["codec"].Success switch
            {
                true => match.Groups["codec"].Value,
                false => "aac",
            };

            // Single listing for playlist lookup and size sum — see GetVideoHashList.
            IReadOnlyList<StorageEntry> dirEntries = storage.List(dir.Path, null, recursive: false);

            StorageEntry? playlist = dirEntries.FirstOrDefault(e =>
                !e.IsDirectory
                && storage.GetName(e.Path).EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)
            );
            if (playlist is null)
                continue;

            string playlistPath = playlist.Path;
            long dirSize = dirEntries.Where(e => !e.IsDirectory).Sum(e => e.SizeBytes);

            audioList.Add(
                new()
                {
                    Language = language,
                    Codec = codec,
                    FileName = $"/{storage.GetName(dir.Path)}/{storage.GetName(playlistPath)}",
                    FileHash = ComputeFileHash(storage, playlistPath),
                    FileSize = dirSize,
                }
            );
        }

        return audioList;
    }

    private List<ISubtitle> GetSubtitleHashList(IStorage storage, string hostFolder)
    {
        List<ISubtitle> subtitles = [];

        string subtitleFolder = storage.CombinePath(hostFolder, "subtitles");

        if (!storage.Exists(subtitleFolder))
            return subtitles;

        IReadOnlyList<StorageEntry> subtitleFiles = storage.List(
            subtitleFolder,
            null,
            recursive: false
        );
        foreach (StorageEntry subtitleEntry in subtitleFiles.Where(e => !e.IsDirectory))
        {
            Regex regex = SubtitleFileRegex();
            Match match = regex.Match(subtitleEntry.Path);

            if (!match.Success)
                continue;

            string path = subtitleEntry.Path;

            // Reject binary subtitle formats we can't stream as HLS sidecars; accept
            // every text format (vtt, ass, srt, ssa, sub, webvtt). The bitmap
            // track's OCR sidecar carries the same {lang}.{type} and is hashed in
            // its place, so the track is still represented here.
            string ext = match.Groups["ext"].Value;
            if (SubtitleClassifier.IsBitmapSidecarExtension(ext))
                continue;

            subtitles.Add(
                new()
                {
                    Language = match.Groups["lang"].Value,
                    Type = match.Groups["type"].Value,
                    // A client-facing sidecar URL, not a local disk path — must
                    // always join with '/' regardless of host OS. storage.CombinePath
                    // deliberately returns the driver-NATIVE separator (backslash for
                    // LocalStorageDriver on Windows, per IStorageDriver.DirectorySeparator),
                    // which is correct for on-disk I/O but produced a mixed "/subtitles\file"
                    // FileName on a Windows-hosted install — a malformed URL the player
                    // would fail to resolve.
                    FileName = $"/subtitles/{storage.GetName(path)}",
                    FileHash = ComputeFileHash(storage, path),
                    FileSize = subtitleEntry.SizeBytes,
                    Codec = ext,
                }
            );
        }

        return subtitles;
    }

    private List<IPreview> GetPreviewHashList(
        IStorage storage,
        string hostFolder,
        List<VideoTrack> extraFiles
    )
    {
        IEnumerable<IPreview> sprites = extraFiles
            .Where(file => file.Kind == "sprite")
            .Select(file =>
            {
                string spritePath = storage.CombinePath(
                    hostFolder,
                    Path.GetFileName(file.File).OrEmpty()
                );
                return new IPreview
                {
                    ImageFileName =
                        "/" + (Path.GetFileName(file.File).OrEmpty()).Replace("\\", "/"),
                    ImageFileSize = storage.SizeOrZero(spritePath),
                    ImageFileHash = ComputeFileHash(storage, spritePath),
                };
            });

        IEnumerable<IPreview> times = extraFiles
            .Where(file => file.Kind == "thumbnails")
            .Select(file =>
            {
                string vttPath = storage.CombinePath(
                    hostFolder,
                    Path.GetFileName(file.File).OrEmpty()
                );
                // Read + parse the VTT once — it was previously read twice, once
                // per dimension, doubling the NFS round-trips for the thumbnail track.
                (int Width, int Height) dimensions = GetImageDimensionsFromVtt(storage, vttPath);
                return new IPreview
                {
                    Width = dimensions.Width,
                    Height = dimensions.Height,
                    TimeFileName = "/" + (Path.GetFileName(file.File).OrEmpty()).Replace("\\", "/"),
                    TimeFileSize = storage.SizeOrZero(vttPath),
                    TimeFileHash = ComputeFileHash(storage, vttPath),
                };
            });

        List<IPreview> previews = sprites
            .Zip(times, (sprite, time) =>
                new IPreview
                {
                    Width = time.Width,
                    Height = time.Height,
                    ImageFileName = sprite.ImageFileName,
                    ImageFileSize = sprite.ImageFileSize,
                    ImageFileHash = sprite.ImageFileHash,
                    TimeFileName = time.TimeFileName,
                    TimeFileSize = time.TimeFileSize,
                    TimeFileHash = time.TimeFileHash,
                }
            )
            .ToList();
        return previews;
    }

    private List<IFont> GetFontHashList(IStorage storage, string hostFolder)
    {
        string fontFolder = storage.CombinePath(hostFolder, "fonts");

        List<IFont> fonts = [];

        if (!storage.Exists(fontFolder))
            return fonts;

        IReadOnlyList<StorageEntry> fontFiles = storage.List(fontFolder, null, recursive: false);
        foreach (StorageEntry fontEntry in fontFiles.Where(e => !e.IsDirectory))
        {
            string path = fontEntry.Path;
            fonts.Add(
                new()
                {
                    // See the matching comment in GetSubtitleHashList: a client-facing
                    // sidecar URL must join with '/' regardless of host OS, never the
                    // driver-native separator storage.CombinePath deliberately returns.
                    FileName = $"/fonts/{storage.GetName(path)}",
                    FileHash = ComputeFileHash(storage, path),
                    FileSize = fontEntry.SizeBytes,
                }
            );
        }

        return fonts;
    }

    private async Task<List<IChapter>> GetChapterHashListAsync(
        IStorage storage,
        string hostFolder,
        string file,
        TimeSpan? duration
    )
    {
        string path = storage.CombinePath(hostFolder, file);

        List<IChapter> chapters = [];

        List<IChapter>? parsedChapters = await ParseChaptersAsync(
            storage,
            path,
            hostFolder,
            duration
        );

        foreach (IChapter parsedChapter in parsedChapters ?? [])
        {
            chapters.Add(
                new()
                {
                    EndTime = parsedChapter.EndTime,
                    StartTime = parsedChapter.StartTime,
                    Title = parsedChapter.Title,
                    Id = parsedChapter.Id,
                }
            );
        }

        return chapters;
    }

    private static async Task MoveFolderAsync(
        string sourceFolder,
        string destinationFolder,
        IStorage sourceStorage,
        IStorage destinationStorage
    )
    {
        if (!sourceStorage.Exists(sourceFolder))
            throw new DirectoryNotFoundException($"Source folder not found: {sourceFolder}");

        bool sameBackend =
            ReferenceEquals(sourceStorage, destinationStorage)
            || sourceStorage.Driver.GetType() == destinationStorage.Driver.GetType();

        if (sameBackend)
        {
            sourceStorage.MoveDirectory(sourceFolder, destinationFolder);
            Logger.App($"Moved {sourceFolder} to {destinationFolder}");
            return;
        }

        IReadOnlyList<StorageEntry> entries = sourceStorage.List(
            sourceFolder,
            pattern: null,
            recursive: true
        );

        foreach (StorageEntry entry in entries)
        {
            if (entry.IsDirectory)
                continue;

            string relativePath = entry.Path.StartsWith(
                sourceFolder,
                StringComparison.Ordinal
            ) switch
            {
                true => entry.Path[sourceFolder.Length..].TrimStart('/', '\\'),
                false => entry.Path,
            };

            string destPath = string.Join(
                '/',
                destinationFolder.TrimEnd('/'),
                relativePath.Replace('\\', '/')
            );

            string? parentDir = destinationStorage.GetParent(destPath);
            if (!string.IsNullOrEmpty(parentDir))
                destinationStorage.CreateDirectory(parentDir);

            await using Stream readStream = sourceStorage.OpenRead(entry.Path);
            await using Stream writeStream = destinationStorage.OpenWrite(
                destPath,
                overwrite: true
            );
            await readStream.CopyToAsync(writeStream);
        }

        sourceStorage.DeleteDirectory(sourceFolder, recursive: true);

        Logger.App($"Cross-backend move: {sourceFolder} to {destinationFolder}");
    }

    private static (int Width, int Height) GetImageDimensions(string filePath)
    {
        MagickImageInfo info = new(filePath);

        return ((int)info.Width, (int)info.Height);
    }

    private static (int Width, int Height) GetImageDimensionsFromVtt(
        IStorage storage,
        string filePath
    )
    {
        string vttContents = storage
            .ReadAllTextAsync(filePath, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        Regex regex = ImageDimensions();
        Match match = regex.Match(vttContents);

        if (match.Success)
        {
            int width = int.Parse(match.Groups["width"].Value);
            int height = int.Parse(match.Groups["height"].Value);
            return (width, height);
        }

        return (0, 0);
    }

    private async Task<List<IChapter>?> ParseChaptersAsync(
        IStorage storage,
        string chapterFile,
        string hostFolder,
        TimeSpan? duration
    )
    {
        string text;
        await using (Stream fileStream = storage.OpenRead(chapterFile))
        using (StreamReader reader = new(fileStream))
            text = await reader.ReadToEndAsync();

        List<IChapter> chapters = ParseChaptersVtt(text, duration, out List<IChapter>? repaired);
        if (repaired is not null)
            await _chapterWriterFor(storage)
                .WriteChaptersAsync(
                    hostFolder,
                    [
                        .. repaired.Select(c => new ChapterInfo(
                            TimeSpan.FromMilliseconds(c.StartTime),
                            TimeSpan.FromMilliseconds(c.EndTime),
                            c.Title
                        )),
                    ],
                    CancellationToken.None
                );

        return chapters.Count switch
        {
            0 => null,
            _ => chapters,
        };
    }

    // Chapter files are WEBVTT (see ChapterWriter): a WEBVTT header, then cues
    // of an optional id line, a `HH:MM:SS.mmm --> HH:MM:SS.mmm` timing line,
    // and a title payload. The general subtitle parser cannot read this shape
    // and degrades to one garbage entry per line, so chapters are parsed here
    // directly. Cues are found by their timing lines, not by blank lines: older
    // files run their cues together with no blank line between them, and split
    // on blank lines a whole episode read as its first cue.
    internal static List<IChapter> ParseChaptersVtt(string text) =>
        ParseChaptersVtt(text, null, out List<IChapter>? _);

    internal static List<IChapter> ParseChaptersVtt(
        string text,
        TimeSpan? duration,
        out List<IChapter>? repairedFile
    )
    {
        repairedFile = null;
        List<IChapter> chapters = ReadChapterCues(text);
        if (chapters.Count == 0)
            return chapters;

        if (RepairChapters(chapters, duration))
            repairedFile = [.. chapters];

        return NormalizeChapters(chapters);
    }

    /// <summary>True when the chapters.vtt text holds only unnamed chapters or a point marker.</summary>
    internal static bool IsUnnamedChaptersVtt(string text) =>
        IsUnnamedChapterList(ReadChapterCues(text));

    // Unnamed: every title is empty, "Chapter N", a bare number or a timestamp,
    // or any entry has no length (start == end).
    internal static bool IsUnnamedChapterList(IReadOnlyList<IChapter> chapters) =>
        chapters.Count > 0
        && (
            chapters.Any(c => c.EndTime <= c.StartTime)
            || chapters.All(c => IsUnnamedChapterTitle(c.Title))
        );

    internal static bool IsUnnamedChapterTitle(string? title) =>
        string.IsNullOrWhiteSpace(title) || UnnamedChapterTitleRegex().IsMatch(title.Trim());

    private static List<IChapter> ReadChapterCues(string text)
    {
        List<IChapter> chapters = [];
        if (string.IsNullOrWhiteSpace(text))
            return chapters;

        string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');

        int index = 0;
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            Match timing = ChapterTimingRegex().Match(lines[lineIndex].Trim());
            if (!timing.Success)
                continue;

            int start = ParseVttTimestampMs(timing.Groups[1].Value);
            int end = ParseVttTimestampMs(timing.Groups[2].Value);
            if (start < 0 || end < 0)
                continue;

            string next = (lineIndex + 1 < lines.Length) switch
            {
                true => lines[lineIndex + 1].Trim(),
                false => string.Empty,
            };
            string title = ChapterTimingRegex().IsMatch(next) switch
            {
                true => string.Empty,
                false => next,
            };

            chapters.Add(
                new()
                {
                    Id = index++,
                    StartTime = start,
                    EndTime = end,
                    Title = title,
                }
            );
        }

        return chapters;
    }

    // A point marker (end not after start) runs to the next chapter's start, the
    // last one to the item's duration, so a client can place the playhead in it.
    // A list with only unnamed titles and some real lengths drops its point
    // markers and is numbered "Chapter 1..N".
    private const int MinUnnamedChapterMs = 1000;

    private static bool RepairChapters(List<IChapter> chapters, TimeSpan? duration)
    {
        bool repaired = false;

        bool allUnnamed = chapters.All(c => IsUnnamedChapterTitle(c.Title));
        if (allUnnamed && chapters.Any(c => c.EndTime > c.StartTime))
            if (chapters.RemoveAll(c => c.EndTime <= c.StartTime) > 0)
                repaired = true;

        int durationMs = (int)(duration?.TotalMilliseconds ?? 0);

        for (int i = 0; i < chapters.Count; i++)
        {
            IChapter chapter = chapters[i];
            if (chapter.EndTime <= chapter.StartTime)
            {
                int end = (i + 1 < chapters.Count) switch
                {
                    true => chapters[i + 1].StartTime,
                    false => durationMs,
                };
                if (end > chapter.StartTime)
                {
                    chapter.EndTime = end;
                    repaired = true;
                }
            }

            if (string.IsNullOrWhiteSpace(chapter.Title))
            {
                chapter.Title = $"Chapter {i + 1}";
                repaired = true;
            }
        }

        // An unnamed chapter shorter than this joins the chapter before it.
        if (allUnnamed)
            for (int s = chapters.Count - 1; s > 0; s--)
                if (chapters[s].EndTime - chapters[s].StartTime < MinUnnamedChapterMs)
                {
                    chapters[s - 1].EndTime = Math.Max(
                        chapters[s - 1].EndTime,
                        chapters[s].EndTime
                    );
                    chapters.RemoveAt(s);
                    repaired = true;
                }

        if (allUnnamed)
            for (int n = 0; n < chapters.Count; n++)
            {
                string numbered = $"Chapter {n + 1}";
                if (chapters[n].Title != numbered)
                {
                    chapters[n].Title = numbered;
                    repaired = true;
                }
            }

        return repaired;
    }

    // A chapter list should span the whole item from 0. Some sources mark only
    // a late chapter (e.g. a lone "Credits" cue starting at 29:58), which leaves
    // the player with a single marker floating near the end and no way to seek
    // the opening via chapters. When the first parsed chapter starts after 0,
    // prepend an opening chapter covering 0 -> firstStart so the timeline is
    // complete and every chapter set is usable. Ids are re-sequenced from 0.
    private static List<IChapter> NormalizeChapters(List<IChapter> chapters)
    {
        if (chapters.Count == 0)
            return chapters;

        if (chapters[0].StartTime > 0)
            chapters.Insert(
                0,
                new()
                {
                    StartTime = 0,
                    EndTime = chapters[0].StartTime,
                    Title = "Start",
                }
            );

        for (int i = 0; i < chapters.Count; i++)
            chapters[i].Id = i;

        return chapters;
    }

    // Parse a `HH:MM:SS.mmm` (or `MM:SS.mmm`) WEBVTT timestamp into whole
    // milliseconds. Returns -1 for unparseable input so the caller can skip it.
    private static int ParseVttTimestampMs(string timestamp)
    {
        string[] parts = timestamp.Split(':');
        double hours = 0;
        double minutes;
        double seconds;

        if (parts.Length == 3)
        {
            if (
                !double.TryParse(
                    parts[0],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out hours
                )
                || !double.TryParse(
                    parts[1],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out minutes
                )
                || !double.TryParse(
                    parts[2],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out seconds
                )
            )
                return -1;
        }
        else if (parts.Length == 2)
        {
            if (
                !double.TryParse(
                    parts[0],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out minutes
                )
                || !double.TryParse(
                    parts[1],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out seconds
                )
            )
                return -1;
        }
        else
        {
            return -1;
        }

        double totalSeconds = hours * 3600 + minutes * 60 + seconds;
        return (int)Math.Round(totalSeconds * 1000);
    }

    [GeneratedRegex(
        @"^((?:\d{1,3}:)?\d{2}:\d{2}(?:\.\d{1,3})?)\s+-->\s+((?:\d{1,3}:)?\d{2}:\d{2}(?:\.\d{1,3})?)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ChapterTimingRegex();

    [GeneratedRegex(
        @"^(?:chapter\s*\d+|\d+|\d{1,3}(?::\d{1,2}){1,2}(?:[.,]\d+)?)$",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex UnnamedChapterTitleRegex();

    private static List<VideoTrack> GetExtraFiles(IStorage storage, string hostFolder)
    {
        List<VideoTrack> tracks = [];

        IReadOnlyList<StorageEntry> files = storage.List(hostFolder, null, recursive: false);

        // Index every thumb/sprite candidate first so we can pair a VTT with
        // a same-stem WEBP. Stale VTT files from a previous re-encode (e.g.
        // thumbs_320x178.vtt) used to be registered alongside the live sprite
        // (thumbs_320x180.webp), and the player followed the VTT's cues to a
        // non-existent webp — 404 every hover.
        Dictionary<string, string> spriteByStem = new(StringComparer.OrdinalIgnoreCase);
        List<(string Name, string Stem)> vttCandidates = [];

        // An empty sheet or cue file is a rebuild that was stopped before ffmpeg
        // wrote it; registering it replaces a working preview with nothing.
        foreach (StorageEntry entry in files.Where(e => !e.IsDirectory && !IsEmptyPreviewFile(e)))
        {
            string name = storage.GetName(entry.Path);
            string stem = storage.GetNameWithoutExtension(entry.Path);

            if (name.StartsWith("chapter"))
                tracks.Add(new() { File = "/" + name, Kind = "chapters" });
            else if (name.StartsWith("skipper"))
                tracks.Add(new() { File = "/" + name, Kind = "skippers" });
            else if (
                (
                    name.StartsWith("sprite")
                    || name.StartsWith("preview")
                    || name.StartsWith("thumb")
                ) && entry.Path.EndsWith("vtt")
            )
                vttCandidates.Add((name, stem));
            else if (
                (name.StartsWith("sprite") || name.StartsWith("thumb"))
                && entry.Path.EndsWith("webp")
            )
            {
                spriteByStem[stem] = name;
                tracks.Add(new() { File = "/" + name, Kind = "sprite" });
            }
            else if (name.StartsWith("fonts"))
                tracks.Add(new() { File = "/" + name, Kind = "fonts" });
        }

        // Only register VTTs whose basename has a matching sprite WEBP on
        // disk. Drops stale VTTs left behind when the sprite was re-rendered
        // at a different dimension and the old VTT wasn't cleaned up.
        // The older encoder named the pair sprite.webp + previews.vtt, so a stem
        // comparison alone drops that cue file and leaves a sheet no client can
        // read — the scrub bubble draws the time and no image.
        foreach ((string name, string stem) in vttCandidates)
        {
            bool paired =
                spriteByStem.ContainsKey(stem)
                || (
                    stem.Equals("previews", StringComparison.OrdinalIgnoreCase)
                    && spriteByStem.ContainsKey("sprite")
                );

            if (paired)
                tracks.Add(new() { File = "/" + name, Kind = "thumbnails" });
        }

        return tracks;
    }

    private static bool IsEmptyPreviewFile(StorageEntry entry) =>
        entry.SizeBytes == 0 && (entry.Path.EndsWith(".webp") || entry.Path.EndsWith(".vtt"));

    private static List<Subtitle> GetSubtitles(IStorage storage, string hostFolder)
    {
        string subtitleFolder = storage.CombinePath(hostFolder, "subtitles");

        List<Subtitle> subtitles = [];

        if (!storage.Exists(subtitleFolder))
            return subtitles;

        IReadOnlyList<StorageEntry> subtitleFiles = storage.List(
            subtitleFolder,
            null,
            recursive: false
        );

        // First pass: index every .vtt by {lang}|{type} so we can spot bitmap subs
        // (.sup / .vob) whose OCR pass left no companion .vtt behind. Without this
        // an orphaned bitmap silently disappears from the API track list and the
        // operator has no signal the OCR failed.
        HashSet<string> vttKeys = new(StringComparer.OrdinalIgnoreCase);
        foreach (StorageEntry subtitleEntry in subtitleFiles.Where(e => !e.IsDirectory))
        {
            Match vttMatch = SubtitleFileRegex().Match(subtitleEntry.Path);
            if (vttMatch.Success && vttMatch.Groups["ext"].Value == "vtt")
                vttKeys.Add($"{vttMatch.Groups["lang"].Value}|{vttMatch.Groups["type"].Value}");
        }

        foreach (StorageEntry subtitleEntry in subtitleFiles.Where(e => !e.IsDirectory))
        {
            Regex regex = SubtitleFileRegex();
            Match match = regex.Match(subtitleEntry.Path);

            if (!match.Success)
                continue;

            // Reject binary subtitle formats; accept every text format.
            string ext = match.Groups["ext"].Value;
            if (SubtitleClassifier.IsBitmapSidecarExtension(ext))
            {
                string siblingKey = $"{match.Groups["lang"].Value}|{match.Groups["type"].Value}";
                if (!vttKeys.Contains(siblingKey))
                    Logger.App(
                        $"Orphaned bitmap subtitle (no sibling .vtt): {Path.GetFileName(subtitleEntry.Path)} — OCR likely failed or never ran"
                    );
                continue;
            }

            subtitles.Add(
                new()
                {
                    Language = match.Groups["lang"].Value,
                    Type = match.Groups["type"].Value,
                    Ext = ext,
                }
            );
        }

        return subtitles;
    }
}
