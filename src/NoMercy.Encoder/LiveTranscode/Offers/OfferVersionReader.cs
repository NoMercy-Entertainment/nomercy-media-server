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

using NoMercy.Database.Models.Media;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>
/// Lists what one library file holds that plays without an encode. A probed fact wins over
/// the master playlist. A picture or sound without a known codec is left out.
/// </summary>
public static class OfferVersionReader
{
    private const string UnknownContainer = "other";
    private const double BitsPerByte = 8;
    private const double BitsPerKilobit = 1000;

    public static List<OfferVersion> Read(OfferSource source) =>
        source switch
        {
            { IsPlaylist: false } => ReadSingleFile(source),
            { NeedsMaster: true } => ReadMaster(source),
            _ => ReadProbedPlaylist(source),
        };

    private static List<OfferVersion> ReadSingleFile(OfferSource source)
    {
        StoredVideo? file = source.Videos.Find(video => video.IsSourceFile);
        if (file?.Container is not { } container)
            return [];

        return ToList(
            new()
            {
                Source = source,
                Container = container,
                Video = file.Facts,
                TotalKbps = file.TotalKbps,
                Sounds =
                [
                    .. source
                        .Sounds.Where(sound => sound.IsSourceFile)
                        .Select(sound => sound.Facts ?? new()),
                ],
            }
        );
    }

    private static List<OfferVersion> ReadProbedPlaylist(OfferSource source) =>
        [
            .. source
                .Videos.Where(video => video.VariantUri is not null)
                .SelectMany(video =>
                    ToList(
                        new()
                        {
                            Source = source,
                            Container = video.Container ?? UnknownContainer,
                            VariantUri = video.VariantUri,
                            CodecTag = video.CodecTag,
                            Video = WithBitrate(video.Facts ?? new(), video, source),
                            TotalKbps = ReadTotalKbps(source, video) ?? video.TotalKbps,
                            Sounds = ReadProbedSounds(source, video),
                        }
                    )
                ),
        ];

    private static List<SoundFacts> ReadProbedSounds(OfferSource source, StoredVideo video) =>
        [
            .. source
                .Sounds.Where(sound => !sound.IsSourceFile || sound.FileName == video.FileName)
                .Select(sound => ReadPlaylistSound(source, sound, stated: null)),
        ];

    private static List<OfferVersion> ReadMaster(OfferSource source) =>
        [
            .. HlsMasterVariantReader
                .Read(source.MasterText)
                .SelectMany(variant =>
                {
                    StoredVideo? stored = source.Videos.Find(video =>
                        IsSameFile(video, variant.Uri)
                    );
                    VideoFacts facts = Join(stored?.Facts, variant.Video);
                    return ToList(
                        new()
                        {
                            Source = source,
                            Container = stored?.Container ?? UnknownContainer,
                            VariantUri = variant.Uri,
                            CodecTag = variant.CodecTag ?? stored?.CodecTag,
                            Video = stored is null ? facts : WithBitrate(facts, stored, source),
                            TotalKbps = ReadTotalKbps(source, stored) ?? variant.TotalKbps,
                            Sounds = [.. variant.Sound.Select(sound => ReadSound(source, sound))],
                        }
                    );
                }),
        ];

    /// <summary>The stored name starts with a slash; the playlist writes a relative, encoded address.</summary>
    public static bool IsSameFile(IHash stored, string uri) =>
        stored.FileName.TrimStart('/') == Uri.UnescapeDataString(uri).TrimStart('/');

    private static SoundFacts ReadSound(OfferSource source, HlsMasterSound sound)
    {
        StoredAudio? stored = sound.Uri is { } uri
            ? source.Sounds.Find(audio => IsSameFile(audio, uri))
            : null;
        return stored is null ? sound.Facts : ReadPlaylistSound(source, stored, sound.Facts);
    }

    private static SoundFacts ReadPlaylistSound(
        OfferSource source,
        StoredAudio stored,
        SoundFacts? stated
    )
    {
        SoundFacts facts = stored.Facts ?? new();
        return facts with
        {
            Codec = facts.Codec ?? stated?.Codec,
            Version = facts.Version ?? stated?.Version,
            Channels = facts.Channels ?? stated?.Channels,
            BitrateKbps = facts.BitrateKbps ?? ReadKbps(stored.FileSize, source),
            Language = facts.Language ?? stated?.Language ?? ReadLanguage(stored),
        };
    }

    private static string? ReadLanguage(StoredAudio stored) =>
        stored.Language is null or "" or "und" ? null : stored.Language;

    private static VideoFacts Join(VideoFacts? probed, VideoFacts stated) =>
        probed is null
            ? stated
            : probed with
            {
                Codec = probed.Codec ?? stated.Codec,
                Width = probed.Width ?? stated.Width,
                Height = probed.Height ?? stated.Height,
                FrameRate = probed.FrameRate ?? stated.FrameRate,
                BitDepth = probed.BitDepth ?? stated.BitDepth,
                Range = probed.Range ?? stated.Range,
            };

    // The folder is the picture alone only when the sound has folders of its own.
    private static VideoFacts WithBitrate(
        VideoFacts facts,
        StoredVideo stored,
        OfferSource source
    ) =>
        source.HasSoundPlaylists
            ? facts with
            {
                BitrateKbps = ReadKbps(stored.FileSize, source),
            }
            : facts;

    /// <summary>The picture and its largest sound together, when the size of both is known.</summary>
    private static int? ReadTotalKbps(OfferSource source, StoredVideo? picture)
    {
        List<StoredAudio> sounds = source.Sounds.FindAll(sound => !sound.IsSourceFile);
        if (picture?.FileSize is not > 0 || sounds.Exists(sound => sound.FileSize is not > 0))
            return null;

        return ReadKbps(picture.FileSize + (sounds.Max(sound => sound.FileSize) ?? 0), source);
    }

    private static int? ReadKbps(long? bytes, OfferSource source)
    {
        if (bytes is not > 0 || source.DurationSeconds is not > 0)
            return null;

        double? kbps = bytes * BitsPerByte / BitsPerKilobit / source.DurationSeconds;
        return kbps is >= 1 and < int.MaxValue ? Convert.ToInt32(kbps) : null;
    }

    private static List<OfferVersion> ToList(VersionFacts version)
    {
        OfferVideo? video = version.Video is null
            ? null
            : OfferVideo.From(version.Video, version.CodecTag);
        List<OfferSound> sounds = [.. version.Sounds.Select(OfferSound.From).OfType<OfferSound>()];
        bool hasUnreadablePicture = version.Video is not null && video is null;
        bool hasOnlyUnreadableSound = version.Sounds.Count > 0 && sounds.Count == 0;
        if (hasUnreadablePicture || hasOnlyUnreadableSound)
            return [];

        return
        [
            new()
            {
                Id = $"v:{version.Source.FileId}:{version.VariantUri}",
                Url = version.Source.Url,
                VariantUri = version.VariantUri,
                Container = version.Container,
                BitrateKbps = version.TotalKbps,
                Video = video,
                Sound = sounds,
            },
        ];
    }

    private sealed record VersionFacts
    {
        public required OfferSource Source { get; init; }

        public required string Container { get; init; }

        public string? VariantUri { get; init; }

        public string? CodecTag { get; init; }

        /// <summary>Null when the file has no picture.</summary>
        public VideoFacts? Video { get; init; }

        public int? TotalKbps { get; init; }

        public required List<SoundFacts> Sounds { get; init; }
    }
}
