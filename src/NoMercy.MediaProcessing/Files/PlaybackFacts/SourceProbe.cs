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

using Newtonsoft.Json.Linq;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>Asks ffprobe for the facts of a file, or of the first piece of a playlist.</summary>
public sealed class SourceProbe(IMediaAnalyzer analyzer, Hdr10PlusReader hdr10PlusReader)
{
    private const string Hdr10 = "hdr10";
    private const string Hdr10Plus = "hdr10plus";

    // The analyzer takes an input as it is only when it gets arguments for it.
    private static readonly string[] FileArguments = ["-hide_banner"];
    private static readonly string[] JoinedPiecesArguments = ["-f", "mp4"];

    /// <param name="initPath">The init section, without which ffprobe cannot read an fMP4 piece.</param>
    public async Task<ProbedSource> ProbeAsync(
        IStorage storage,
        string path,
        string? initPath,
        CancellationToken ct
    )
    {
        await using LocalPathLease file = await storage.AcquireLocalPathAsync(path, ct);
        await using LocalPathLease? init = initPath is null
            ? null
            : await storage.AcquireLocalPathAsync(initPath, ct);
        string input = init is null ? file.Path : $"concat:{init.Path}|{file.Path}";
        string[] arguments = init is null ? FileArguments : JoinedPiecesArguments;
        return await ProbeAsync(input, arguments, ct);
    }

    /// <param name="input">A path or url that ffprobe opens itself.</param>
    /// <param name="arguments">What ffprobe needs before the input.</param>
    public async Task<ProbedSource> ProbeAsync(
        string input,
        string[] arguments,
        CancellationToken ct
    )
    {
        MediaInfo info = await analyzer.AnalyzeAsync(input, arguments, ct);
        JObject ffprobe =
            info.Ffprobe ?? throw new InvalidOperationException($"No ffprobe output for '{input}'");
        VideoFacts? video = SourceFactsReader.ReadVideo(ffprobe);
        if (
            video is { Range: Hdr10 }
            && await hdr10PlusReader.IsOnFirstFrameAsync(input, arguments, ct)
        )
            video = video with { Range = Hdr10Plus };

        return new(ffprobe, video, SourceFactsReader.ReadSound(ffprobe));
    }
}
