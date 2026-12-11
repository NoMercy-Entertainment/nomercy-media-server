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

using System.Text.RegularExpressions;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Bundle;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Pipeline;
using NoMercy.Storage;

namespace NoMercy.Encoder.Output;

/// <summary>
/// Rebuilds a minimal but complete <see cref="OutputPlan"/> purely from what's
/// actually published under an HLS output directory — <c>video_*/</c>,
/// <c>audio_*/</c>, and <c>subtitles/*/</c> — independent of any encode plan
/// held in memory.
///
/// A title encoded as a sequential cascade of independent preset bundles (or
/// a single preset the decode-aware bundler split into several
/// self-finalizing <c>Whole</c> bundles) has each bundle publish against only
/// its own slice of the ladder. A plan re-derived from a profile — even a
/// freshly re-planned "merged" one — reflects what the LAST bundle's request
/// describes, not what every bundle actually published; only the filesystem
/// itself is the union. Feeding the plan this reconstructs into
/// <see cref="HlsOutputStrategy.FinalizeAsync"/> makes the master a function
/// of on-disk reality, regardless of how many bundles contributed to it or
/// how many presets were involved.
/// </summary>
public partial class HlsOnDiskPlanReconstructor(
    IMediaAnalyzer mediaAnalyzer,
    IMediaBlueprintWriter? blueprintReader = null
)
{
    // MediaBlueprintWriter.ReadAsync has no dependency on the IMediaBlueprintBuilder
    // ctor param it carries (that's only used by WriteAsync) — building one locally
    // keeps this reconstructor self-contained instead of forcing every construction
    // site (this class is `new()`'d directly, never resolved through DI) to also
    // wire up the blueprint writer's dependency chain.
    private static readonly IMediaBlueprintWriter FallbackBlueprintReader =
        new MediaBlueprintWriter(new MediaBlueprintBuilder());

    private IMediaBlueprintWriter BlueprintReader => blueprintReader ?? FallbackBlueprintReader;

    [GeneratedRegex(
        @"^video_(?<width>\d+)x(?<height>\d+)(?<sdr>_SDR)?$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex VideoRenditionDirRegex();

    // The codec suffix is optional: older encodes published `audio_<lang>/`
    // with no codec token at all (the profile's naming template gained the
    // `_<codec>` suffix later), and this is the FALLBACK tier only reached
    // when no blueprint exists to read the resolved output paths from — see
    // ReconstructAudio. Requiring the suffix here silently dropped every
    // old-naming rendition from the rebuilt master, which is what shipped a
    // title with a missing audio group (plays silent).
    [GeneratedRegex(
        @"^audio_(?<lang>[a-zA-Z]{2,3})(?:_(?<codec>[a-zA-Z0-9]+))?(_\d+)?$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AudioRenditionDirRegex();

    private static readonly HashSet<string> HdrColorTransfers = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        "smpte2084",
        "arib-std-b67",
    };

    /// <param name="requireProbe">Return no video at all when a video on disk cannot be read,
    /// so the caller keeps the master it has instead of writing a guess.</param>
    public async Task<OutputPlan> ReconstructAsync(
        IStorage storage,
        string outputDirectory,
        CancellationToken ct,
        bool requireProbe = false
    )
    {
        (VideoOutputPlan[] videoOutputs, bool anyFmp4) = await ReconstructVideoAsync(
            storage,
            outputDirectory,
            requireProbe,
            ct
        );

        // The blueprint is read once and shared: it is the naming-independent
        // source of truth for rendition discovery (the profile's naming
        // templates — PlaylistNameTemplate, TemplateResolver — are
        // user-customizable, so parsing a directory name is fundamentally
        // fragile). Video stays disk/probe-based even when a blueprint
        // exists: a stream-copied video BlueprintTrack carries no
        // width/height (only a transcoded track's OriginalParams does), so
        // the actual pixel dimensions still have to come from either the
        // `video_<w>x<h>` directory name or probing the file — this
        // reconstructor already does the latter as the authoritative
        // source and only falls back to the name for a failed probe.
        // Subtitles are matched purely by file extension under
        // `subtitles/{lang}/` (never a codec-suffixed name), so they were
        // never exposed to this bug class either.
        MediaBlueprint? blueprint = await BlueprintReader.ReadAsync(storage, outputDirectory, ct);
        IReadOnlyList<BlueprintTrack> blueprintTracks = blueprint
            ?.Encodes.SelectMany(encode => encode.Tracks)
            .ToList()
            ?? [];

        return new OutputPlan(
            Format: OutputFormat.Hls,
            VideoOutputs: videoOutputs,
            AudioOutputs: ReconstructAudio(storage, outputDirectory, blueprintTracks),
            SubtitleOutputs: ReconstructSubtitles(storage, outputDirectory),
            Thumbnails: null,
            HlsOptions: new HlsPlanOptions(
                SegmentType: anyFmp4 switch
                {
                    true => "fmp4",
                    false => "mpegts",
                }
            ),
            // Advertise the WebVTT subtitle renditions in the master. The master
            // generator drops WebVTT subs entirely unless this is true (they are
            // assumed un-chunked and unadvertisable otherwise), which silently
            // stripped every subtitle from a reconstructed master. The chunks
            // already exist on disk, so WriteSubtitleSidecarsAsync no-ops on each
            // one whose playlist is already present (idempotent) — this stays a
            // pure read while still surfacing the subtitles.
            EmitSubtitleWebVttChunks: true
        );
    }

    private async Task<(VideoOutputPlan[] Outputs, bool AnyFmp4)> ReconstructVideoAsync(
        IStorage storage,
        string outputDirectory,
        bool requireProbe,
        CancellationToken ct
    )
    {
        List<VideoOutputPlan> outputs = [];
        bool anyFmp4 = false;

        foreach (string dirName in ListRenditionDirs(storage, outputDirectory, "video_*"))
        {
            Match match = VideoRenditionDirRegex().Match(dirName);
            if (!match.Success)
                continue;

            int dirWidth = int.Parse(match.Groups["width"].Value);
            int dirHeight = int.Parse(match.Groups["height"].Value);
            bool isSdrByName = match.Groups["sdr"].Success;

            string dir = storage.CombinePath(outputDirectory, dirName);
            (
                string? codec,
                int probedWidth,
                int probedHeight,
                bool tenBit,
                string? colorTransfer,
                double frameRate,
                bool isFmp4,
                string? pixelFormat
            ) = await ProbeVideoAsync(storage, dir, ct);

            if (isFmp4)
                anyFmp4 = true;

            int width = (probedWidth > 0) switch
            {
                true => probedWidth,
                false => dirWidth,
            };
            int height = (probedHeight > 0) switch
            {
                true => probedHeight,
                false => dirHeight,
            };

            // Both signals must agree for HDR: the directory-name suffix
            // (authoritative — TemplateResolver.VideoTokens always suffixes a
            // tonemapped-to-SDR rendition with "_SDR") and, when a probe
            // succeeded, the stream's own transfer characteristic. A failed
            // probe falls back to the directory name alone rather than
            // defaulting to SDR — a probe hiccup must never mislabel a real
            // HDR rendition and strip its PQ signaling from the master.
            // HLS has no HDR H.264, and old encodes carry no transfer tag at all.
            bool isHdrOutput = colorTransfer switch
            {
                not null => !isSdrByName && HdrColorTransfers.Contains(colorTransfer),
                _ => !isSdrByName && (codec is null || tenBit),
            };
            if (codec == "h264")
                isHdrOutput = false;

            // Old encodes can hold a playlist that is not named after its folder.
            string? playlistName = PlayablePlaylistName(storage, dir);
            if (requireProbe && codec is null && playlistName is not null)
                return ([], anyFmp4);

            outputs.Add(
                new VideoOutputPlan(
                    Width: width,
                    Height: height,
                    EncoderName: codec ?? "hevc",
                    Crf: 0,
                    BitrateKbps: 0,
                    Preset: null,
                    Profile: null,
                    Level: null,
                    TenBit: tenBit,
                    // The probed format, not an assumed one: a 4:4:4 or 4:2:2
                    // rendition is Range Extensions, and the master's codec
                    // string is derived from this field.
                    PixelFormat: pixelFormat
                        ?? (
                            tenBit switch
                            {
                                true => "yuv420p10le",
                                false => "yuv420p",
                            }
                        ),
                    MapLabel: "[v0]",
                    ExtraFlags: [],
                    FrameRate: (frameRate > 0) switch
                    {
                        true => frameRate,
                        false => 23.976,
                    },
                    SegmentNameTemplate: $"{dirName}/{dirName}",
                    PlaylistNameTemplate: $"{dirName}/{playlistName ?? dirName}",
                    VideoRange: isHdrOutput switch
                    {
                        true => VideoRangeMapping.ForHdrTransfer(colorTransfer),
                        false => VideoRange.Sdr,
                    }
                )
            );
        }

        return (outputs.ToArray(), anyFmp4);
    }

    /// <summary>
    /// PRIMARY: the encoder's own per-item <see cref="MediaBlueprint"/> when one
    /// is present. FALLBACK: a lenient parse of the on-disk <c>audio_*/</c>
    /// directory names, for encodes that predate the blueprint. The blueprint
    /// is authoritative because <see cref="BlueprintTrack.Files"/> are the
    /// RESOLVED output paths the encoder actually wrote — correct regardless
    /// of what naming template produced them — where a directory-name parse
    /// has to assume the template's shape and breaks the moment a custom
    /// profile (or an older encoder version) names things differently.
    /// </summary>
    private AudioOutputPlan[] ReconstructAudio(
        IStorage storage,
        string outputDirectory,
        IReadOnlyList<BlueprintTrack> blueprintTracks
    )
    {
        AudioOutputPlan[] fromBlueprint = ReconstructAudioFromBlueprint(blueprintTracks);
        return (fromBlueprint.Length > 0) switch
        {
            true => fromBlueprint,
            false => ReconstructAudioFromDisk(storage, outputDirectory),
        };
    }

    private static AudioOutputPlan[] ReconstructAudioFromBlueprint(
        IReadOnlyList<BlueprintTrack> blueprintTracks
    )
    {
        List<AudioOutputPlan> outputs = [];

        // Files.Count == 0 is a track the blueprint recorded but that never
        // produced a live artifact (dropped / superseded by a later preset
        // run) — correctly contributes nothing to the master.
        foreach (
            BlueprintTrack track in blueprintTracks.Where(track =>
                track is { Kind: "audio", Files.Count: > 0 }
            )
        )
        {
            string? playlistFile = track.Files.FirstOrDefault(file =>
                file.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)
            );
            if (playlistFile is null)
                continue;

            string playlistTemplate = playlistFile[..^".m3u8".Length];
            string language = string.IsNullOrWhiteSpace(track.SourceLanguage) switch
            {
                true => "und",
                false => track.SourceLanguage,
            };
            string codec = ResolveAudioCodecToken(track, playlistFile);

            outputs.Add(
                new AudioOutputPlan(
                    EncoderName: codec,
                    BitrateKbps: 0,
                    Channels: 2,
                    SampleRate: 48000,
                    Action: StreamAction.Copy,
                    Language: language,
                    MapLabel: "0:a:0",
                    SegmentNameTemplate: playlistTemplate,
                    PlaylistNameTemplate: playlistTemplate,
                    SourceCodecName: codec
                )
            );
        }

        return outputs.ToArray();
    }

    /// <summary>
    /// The GROUP-ID naming token — purely a label distinguishing renditions in
    /// the master; playback always resolves through <see cref="BlueprintTrack.Files"/>,
    /// never this value. Parsed from the resolved rendition directory when it
    /// still follows the conventional <c>audio_&lt;lang&gt;_&lt;codec&gt;</c>
    /// shape, falling back to the blueprint's recorded source codec, then "aac".
    /// </summary>
    private static string ResolveAudioCodecToken(BlueprintTrack track, string playlistFile)
    {
        string? renditionDir = StoragePathHelpers.GetParent(playlistFile);
        string dirName = string.IsNullOrEmpty(renditionDir) switch
        {
            true => string.Empty,
            false => StoragePathHelpers.GetName(renditionDir),
        };

        Match match = AudioRenditionDirRegex().Match(dirName);
        if (match.Success && match.Groups["codec"].Success)
            return match.Groups["codec"].Value;

        return string.IsNullOrWhiteSpace(track.SourceCodec) switch
        {
            true => "aac",
            false => track.SourceCodec,
        };
    }

    private static AudioOutputPlan[] ReconstructAudioFromDisk(
        IStorage storage,
        string outputDirectory
    )
    {
        List<AudioOutputPlan> outputs = [];

        foreach (string dirName in ListRenditionDirs(storage, outputDirectory, "audio_*"))
        {
            Match match = AudioRenditionDirRegex().Match(dirName);
            if (!match.Success)
                continue;

            string language = match.Groups["lang"].Value;
            // Old-naming dirs (`audio_jpn`) carry no codec token — default to
            // aac, the group the master's video stream references by default
            // (PlaylistGenerator.GenerateMasterPlaylist's AUDIO="audio_aac").
            string codec = match.Groups["codec"].Success switch
            {
                true => match.Groups["codec"].Value,
                false => "aac",
            };

            outputs.Add(
                new AudioOutputPlan(
                    EncoderName: codec,
                    BitrateKbps: 0,
                    Channels: 2,
                    SampleRate: 48000,
                    Action: StreamAction.Copy,
                    Language: language,
                    MapLabel: "0:a:0",
                    SegmentNameTemplate: $"{dirName}/{dirName}",
                    PlaylistNameTemplate: $"{dirName}/{PlayablePlaylistName(storage, storage.CombinePath(outputDirectory, dirName)) ?? dirName}",
                    SourceCodecName: codec
                )
            );
        }

        return outputs.ToArray();
    }

    private static SubtitleOutputPlan[] ReconstructSubtitles(
        IStorage storage,
        string outputDirectory
    )
    {
        List<SubtitleOutputPlan> outputs = [];
        string subtitlesRoot = storage.CombinePath(outputDirectory, "subtitles");
        if (!storage.Exists(subtitlesRoot))
            return [];

        foreach (StorageEntry languageEntry in storage.List(subtitlesRoot, "*", recursive: false))
        {
            if (!languageEntry.IsDirectory)
                continue;

            string language = storage.GetName(languageEntry.Path);

            foreach (
                StorageEntry trackEntry in storage.List(languageEntry.Path, "*", recursive: false)
            )
            {
                if (trackEntry.IsDirectory)
                    continue;

                string fileName = storage.GetName(trackEntry.Path);
                (SubtitleCodecType? codecType, string variant) = ClassifySubtitleFile(fileName);
                if (codecType is null)
                    continue;

                outputs.Add(
                    new SubtitleOutputPlan(
                        OutputCodec: codecType.Value,
                        Action: StreamAction.Extract,
                        Language: language,
                        SourceIndex: 0,
                        MapLabel: null,
                        Variant: variant
                    )
                );
            }
        }

        return outputs.ToArray();
    }

    private static (SubtitleCodecType? CodecType, string Variant) ClassifySubtitleFile(
        string fileName
    )
    {
        if (fileName.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
            return (SubtitleCodecType.WebVtt, fileName[..^".m3u8".Length]);
        if (fileName.EndsWith(".ass", StringComparison.OrdinalIgnoreCase))
            return (SubtitleCodecType.Ass, fileName[..^".ass".Length]);
        if (fileName.EndsWith(".srt", StringComparison.OrdinalIgnoreCase))
            return (SubtitleCodecType.Srt, fileName[..^".srt".Length]);

        return (null, string.Empty);
    }

    /// <summary>The folder's playlist name without extension; null when it holds no media segments.</summary>
    public static string? PlayablePlaylistName(IStorage storage, string renditionDir)
    {
        List<(string Name, long Size)> files =
        [
            .. storage
                .List(renditionDir, null, recursive: false)
                .Where(entry => !entry.IsDirectory)
                .Select(entry => (storage.GetName(entry.Path), entry.SizeBytes)),
        ];

        if (!files.Any(file => file.Size > 0 && IsMediaSegment(file.Name)))
            return null;

        string ownName = storage.GetName(renditionDir) + ".m3u8";
        return files
            .Select(file => file.Name)
            .Where(name => name.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(name => name.Equals(ownName, StringComparison.OrdinalIgnoreCase))
            .ThenBy(name => name, StringComparer.Ordinal)
            .Select(name => name[..^".m3u8".Length])
            .FirstOrDefault();
    }

    private static bool IsMediaSegment(string name) =>
        !name.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)
        && !name.EndsWith(".nmpart", StringComparison.OrdinalIgnoreCase)
        && !name.Equals("init.mp4", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> ListRenditionDirs(
        IStorage storage,
        string outputDirectory,
        string pattern
    ) =>
        storage
            .List(outputDirectory, pattern, recursive: false)
            .Where(entry => entry.IsDirectory)
            .Select(entry => storage.GetName(entry.Path));

    private async Task<(
        string? Codec,
        int Width,
        int Height,
        bool TenBit,
        string? ColorTransfer,
        double FrameRate,
        bool IsFmp4,
        string? PixelFormat
    )> ProbeVideoAsync(IStorage storage, string dir, CancellationToken ct)
    {
        string initPath = storage.CombinePath(dir, "init.mp4");
        bool isFmp4 = storage.Exists(initPath);
        string? probePath = isFmp4 switch
        {
            true => initPath,
            false => FindFirstSegment(storage, dir),
        };

        if (probePath is null)
            return (null, 0, 0, false, null, 0, isFmp4, null);

        try
        {
            MediaInfo info = await mediaAnalyzer.AnalyzeAsync(probePath, storage, ct);
            VideoStreamInfo? stream = info.VideoStreams.FirstOrDefault();
            return stream switch
            {
                null => (null, 0, 0, false, null, 0, isFmp4, null),
                _ => (
                    stream.Codec,
                    stream.Width,
                    stream.Height,
                    stream.BitDepth >= 10,
                    stream.ColorTransfer,
                    stream.FrameRate,
                    isFmp4,
                    stream.PixelFormat
                ),
            };
        }
        catch (Exception)
        {
            // A corrupt/missing init segment must not sink the whole
            // reconstruction — the caller falls back to the directory-name
            // width/height/HDR signal for this one rendition.
            return (null, 0, 0, false, null, 0, isFmp4, null);
        }
    }

    private static string? FindFirstSegment(IStorage storage, string dir) =>
        storage
            .List(dir, "*", recursive: false)
            .Where(entry =>
                !entry.IsDirectory
                && (
                    entry.Path.EndsWith(".m4s", StringComparison.OrdinalIgnoreCase)
                    || entry.Path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)
                )
            )
            .Select(entry => entry.Path)
            .FirstOrDefault();
}
