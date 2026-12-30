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
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Encoder.Profiles;
using NoMercy.Storage;

namespace NoMercy.Encoder.LiveTranscode;

/// <summary>The files of a live session: .ts pieces, or fMP4 pieces that the player joins with one init piece.</summary>
public sealed record LivePieceFormat
{
    public const string PiecePrefix = "seg_";
    public const string InitPattern = InitPrefix + "*" + InitExtension;

    private const string InitPrefix = "init_";
    private const string InitExtension = ".mp4";

    public static readonly LivePieceFormat TransportStream = new()
    {
        Extension = ".ts",
        MediaType = "video/mp2t",
    };

    public static readonly LivePieceFormat FragmentedMp4 = new()
    {
        Extension = ".m4s",
        MediaType = "video/mp4",
        HasInitPiece = true,
    };

    public required string Extension { get; init; }

    public required string MediaType { get; init; }

    public bool HasInitPiece { get; private init; }

    /// <summary>The name of every piece, as ffmpeg numbers them.</summary>
    public string NumberedName => $"{PiecePrefix}%05d{Extension}";

    /// <summary>The name of every piece, to list them in a folder.</summary>
    public string SearchPattern => $"{PiecePrefix}*{Extension}";

    public string NameOf(int index) => $"{PiecePrefix}{Number(index)}{Extension}";

    /// <summary>Each run writes an init piece of its own, so none is overwritten while a player reads it.</summary>
    public static string InitNameOf(int firstIndex) =>
        $"{InitPrefix}{Number(firstIndex)}{InitExtension}";

    /// <returns>Null when the live transcode cannot write this target.</returns>
    public static LivePieceFormat? Find(OfferTarget target) =>
        target.Container switch
        {
            OfferTarget.FragmentedMp4 => FragmentedMp4,
            OfferTarget.TransportStream when !target.HasCodec(VideoCodecType.Av1) =>
                TransportStream,
            _ => null,
        };

    /// <param name="target">The target the player chose; null = the server decided, always in .ts.</param>
    public static LivePieceFormat Of(OfferTarget? target) =>
        target is null
            ? TransportStream
            : Find(target)
                ?? throw new NotSupportedException(
                    $"Target {target.Id} cannot be written in container {target.Container}"
                );

    /// <returns>False too when the codec of the track is not known.</returns>
    public static bool FitsInFragments(AudioStreamInfo? track) =>
        track is not null && FitsInFragments(track.Codec);

    /// <param name="codecName">As ffprobe or an offer writes it.</param>
    public static bool FitsInFragments(string codecName) =>
        PlaybackDecisionEngine.MapAudioCodec(codecName) is { } codec
        && ContainerCompatibility.SupportsAudio(Container.HlsFmp4, codec);

    /// <returns>The path of an init piece that is complete: ffmpeg closes it before the first piece of its run.</returns>
    public static string? FindInitPiece(IStorage storage, string folder)
    {
        if (!storage.Exists(folder))
            return null;

        return storage
            .List(folder, InitPattern, recursive: false)
            .Select(entry => entry.Path)
            .FirstOrDefault(path =>
            {
                string number = storage.GetName(path)[InitPrefix.Length..^InitExtension.Length];
                return storage.Exists(
                    storage.CombinePath(folder, $"{PiecePrefix}{number}{FragmentedMp4.Extension}")
                );
            });
    }

    private static string Number(int index) => index.ToString("D5", CultureInfo.InvariantCulture);
}
