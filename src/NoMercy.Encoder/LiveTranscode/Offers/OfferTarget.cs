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
using NoMercy.Encoder.Codecs;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>Something the server can make while it plays.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record OfferTarget
{
    public const string Copy = "copy";
    public const string Encode = "encode";
    public const string StandardRange = "sdr";
    public const string Hdr10Range = "hdr10";
    public const string HlgRange = "hlg";
    public const string TransportStream = "hls_ts";
    public const string FragmentedMp4 = "hls_fmp4";

    /// <summary>5.1: the most that an app asks today when it starts without a choice.</summary>
    public const int MaxMadeChannels = 6;

    public const int KbpsPerMadeChannel = 64;

    public static int MadeSoundKbps(int channels) => channels * KbpsPerMadeChannel;

    [JsonProperty("id")]
    public required string Id { get; init; }

    /// <summary>Set only when it is made from another file than the one of the offer.</summary>
    [JsonProperty("file_id")]
    public string? FileId { get; init; }

    [JsonProperty("container")]
    public required string Container { get; init; }

    /// <summary>Picture and sound together.</summary>
    [JsonProperty("bitrate_kbps")]
    public int? BitrateKbps { get; init; }

    [JsonProperty("video_action")]
    public required string VideoAction { get; init; }

    [JsonProperty("sound_action")]
    public required string SoundAction { get; init; }

    /// <summary>True when the server makes it slower than it plays, else null: false is not in the contract.</summary>
    [JsonProperty("slow")]
    public bool? Slow { get; init; }

    [JsonProperty("video")]
    public OfferVideo? Video { get; init; }

    [JsonProperty("sound")]
    public required List<OfferSound> Sound { get; init; }

    /// <summary>What the encoder runs to make this target. The player does not get it.</summary>
    [JsonIgnore]
    public required LiveQuality Quality { get; init; }

    public bool HasCodec(VideoCodecType codec) =>
        string.Equals(Video?.Codec, codec.ToString(), StringComparison.OrdinalIgnoreCase);

    /// <returns>A device that takes only this target, so a later quality change keeps its codec and range.</returns>
    public ClientCapabilities ToCapabilities() =>
        new(
            SupportsHdr: Video?.Range is not (null or StandardRange),
            SupportedVideoCodecs: [Quality.Codec],
            MaxAudioChannels: Math.Max(
                Sound.Max(track => track.Channels) ?? MaxMadeChannels,
                MaxMadeChannels
            )
        );
}
