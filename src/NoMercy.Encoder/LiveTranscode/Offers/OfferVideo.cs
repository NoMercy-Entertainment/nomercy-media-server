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

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>
/// The picture of a version or a target. A fact the server does not know is named in
/// <see cref="Unknown"/>; chroma 4:2:0 and a progressive picture are left out.
/// </summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record OfferVideo
{
    private const string PlainChroma = "420";

    [JsonProperty("codec")]
    public required string Codec { get; init; }

    [JsonProperty("codec_tag")]
    public string? CodecTag { get; init; }

    [JsonProperty("profile")]
    public string? Profile { get; init; }

    [JsonProperty("level")]
    public string? Level { get; init; }

    [JsonProperty("width")]
    public required int Width { get; init; }

    [JsonProperty("height")]
    public required int Height { get; init; }

    [JsonProperty("frame_rate")]
    public double? FrameRate { get; init; }

    [JsonProperty("bitrate_kbps")]
    public int? BitrateKbps { get; init; }

    [JsonProperty("bit_depth")]
    public int? BitDepth { get; init; }

    [JsonProperty("chroma")]
    public string? Chroma { get; init; }

    [JsonProperty("range")]
    public string? Range { get; init; }

    [JsonProperty("hdr_version")]
    public string? HdrVersion { get; init; }

    [JsonProperty("interlaced")]
    public bool? Interlaced { get; init; }

    [JsonProperty("unknown")]
    public List<string>? Unknown { get; init; }

    /// <returns>Null when the codec or the size is not known: such a picture cannot be offered.</returns>
    public static OfferVideo? From(VideoFacts facts, string? codecTag = null)
    {
        if (facts is not { Codec: { } codec, Width: { } width, Height: { } height })
            return null;

        List<string> unknown = UnknownNames(facts);
        return new()
        {
            Codec = codec,
            CodecTag = codecTag,
            Profile = facts.Profile,
            Level = facts.Level,
            Width = facts.DisplayWidth ?? width,
            Height = facts.DisplayHeight ?? height,
            FrameRate = facts.FrameRate,
            BitrateKbps = facts.BitrateKbps,
            BitDepth = facts.BitDepth,
            Chroma = facts.Chroma is PlainChroma ? null : facts.Chroma,
            Range = facts.Range,
            HdrVersion = facts.HdrVersion,
            Interlaced = facts.Interlaced is true ? true : null,
            Unknown = unknown.Count > 0 ? unknown : null,
        };
    }

    private static List<string> UnknownNames(VideoFacts facts)
    {
        List<string> unknown = [];
        if (facts.BitDepth is null)
            unknown.Add("bit_depth");
        if (facts.Range is null)
            unknown.Add("range");
        if (facts.FrameRate is null)
            unknown.Add("frame_rate");
        if (facts.Chroma is null)
            unknown.Add("chroma");
        if (facts.Interlaced is null)
            unknown.Add("interlaced");
        return unknown;
    }
}
