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

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>The words of the playback handshake that the server sends, or checks before it logs them.</summary>
public static partial class HandshakeCodes
{
    public const string OfferStale = "offer_stale";
    public const string ServerBusy = "server_busy";
    public const string ServerCannotMake = "server_cannot_make";

    private static readonly HashSet<string> Parts =
    [
        "container",
        "video_decoder",
        "screen",
        "sound_decoder",
        "sound_output",
        "line",
    ];

    /// <summary>Every reason of the contract, in the order of its schema.</summary>
    public static IReadOnlySet<string> Reasons { get; } =
        new HashSet<string>
        {
            "video_codec_missing",
            "sound_codec_missing",
            "container_unsupported",
            "video_profile_unsupported",
            "video_chroma_unsupported",
            "video_bit_depth_unsupported",
            "video_hdr_format_unsupported",
            "video_size_unsupported",
            "video_frame_rate_unsupported",
            "video_level_unsupported",
            "video_bitrate_unsupported",
            "video_interlaced_unsupported",
            "screen_no_hdr",
            "screen_hdr_format_unsupported",
            "sound_version_unsupported",
            "sound_channels_unsupported",
            "sound_sample_rate_unsupported",
            "sound_bit_depth_unsupported",
            "output_passthrough_unsupported",
            "output_channels_unsupported",
            "output_sample_rate_unsupported",
            "video_property_unsupported",
            "screen_property_unsupported",
            "sound_property_unsupported",
            "output_property_unsupported",
            "container_codec_pair_unsupported",
            "video_combination_unsupported",
            "sound_combination_unsupported",
            "measured_decode_error",
            "measured_black_picture",
            "measured_no_sound",
            "device_hot",
            "device_busy",
            "power_saving",
            "low_memory",
            "decoders_in_use",
            "screen_hdcp_missing",
            "turned_off_by_user",
            "output_in_use",
            "line_too_slow",
            "system_says_smooth",
            "system_says_yes",
            "system_says_rough",
            "no_decoder_chip",
            "measured_smooth",
            "measured_dropped_frames",
            "screen_shows_range",
            "screen_shows_base_range",
            "screen_range_mapped",
            "output_plays",
            "output_passthrough",
            "output_bit_perfect",
            "output_resampled",
            "output_downmixed",
            "line_fits",
            "system_no_answer",
            "system_unreliable",
            "source_value_missing",
            "line_not_measured",
            "network_unreachable",
            "source_missing",
            "source_corrupt",
            "source_protected",
            "access_denied",
            "server_error",
            ServerBusy,
            ServerCannotMake,
            OfferStale,
            "stopped_by_user",
            "engine_failed",
            "unexplained_error",
            "nothing_left",
        };

    /// <returns>The text itself, or null when the contract does not know it.</returns>
    public static string? KnownReason(string? reason) =>
        reason is not null && Reasons.Contains(reason) ? reason : null;

    /// <returns>The text itself, or null when the contract does not know it.</returns>
    public static string? KnownPart(string? part) =>
        part is not null && Parts.Contains(part) ? part : null;

    /// <returns>The text itself, or null when it cannot be the name of a property. The list of names is open.</returns>
    public static string? KnownProperty(string? property) =>
        property is not null && PropertyName().IsMatch(property) ? property : null;

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,63}\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PropertyName();
}
