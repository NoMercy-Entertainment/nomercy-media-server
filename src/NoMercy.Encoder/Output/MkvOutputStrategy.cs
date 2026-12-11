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

using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Commands;
using NoMercy.Encoder.Pipeline;
using NoMercy.Storage;

namespace NoMercy.Encoder.Output;

public class MkvOutputStrategy(IStorage storage) : IOutputStrategy
{
    public OutputFormat Format => OutputFormat.Mkv;

    public void ConfigureOutput(
        FfmpegCommandBuilder builder,
        OutputPlan plan,
        string outputDirectory
    )
    {
        string outputPath = Path.Combine(outputDirectory, "output.mkv");
        List<string> mapStreams = [];

        foreach (VideoOutputPlan video in plan.VideoOutputs)
            mapStreams.Add(video.MapLabel);

        foreach (AudioOutputPlan audio in plan.AudioOutputs)
            if (audio.Action is StreamAction.Copy or StreamAction.Transcode)
                mapStreams.Add(audio.MapLabel);

        foreach (SubtitleOutputPlan sub in plan.SubtitleOutputs)
            if (sub.Action is StreamAction.Copy)
                mapStreams.Add(sub.MapLabel ?? $"0:s:{sub.SourceIndex}");

        VideoOutputPlan? primaryVideo = (plan.VideoOutputs.Length > 0) switch
        {
            true => plan.VideoOutputs[0],
            false => null,
        };
        AudioOutputPlan? primaryAudio = (plan.AudioOutputs.Length > 0) switch
        {
            true => plan.AudioOutputs[0],
            false => null,
        };

        Dictionary<string, string>? extraFlags = null;
        if (
            primaryAudio?.Action == StreamAction.Transcode
            && !string.IsNullOrEmpty(primaryAudio.AudioFilter)
        )
        {
            extraFlags = new() { ["-af"] = primaryAudio.AudioFilter };
        }

        builder.AddOutput(
            new(
                FilePath: outputPath,
                VideoCodec: primaryVideo?.EncoderName,
                AudioCodec: primaryAudio?.Action switch
                {
                    StreamAction.Copy => "copy",
                    _ => primaryAudio?.EncoderName,
                },
                Crf: primaryVideo switch
                {
                    { Crf: > 0 } => primaryVideo.Crf,
                    _ => null,
                },
                VideoBitrateKbps: primaryVideo switch
                {
                    { BitrateKbps: > 0 } => primaryVideo.BitrateKbps,
                    _ => null,
                },
                Preset: primaryVideo?.Preset,
                Profile: primaryVideo?.Profile,
                PixelFormat: primaryVideo switch
                {
                    { TenBit: true } => primaryVideo.PixelFormat,
                    _ => null,
                },
                AudioBitrateKbps: primaryAudio?.Action switch
                {
                    StreamAction.Transcode => primaryAudio.BitrateKbps,
                    _ => null,
                },
                MapStreams: [.. mapStreams],
                ExtraFlags: extraFlags
            )
        );
    }

    public Task FinalizeAsync(
        string outputDirectory,
        OutputPlan plan,
        string mediaTitle,
        CancellationToken ct
    )
    {
        // Rename the generic output.mkv to the proper media title
        string sourcePath = Path.Combine(outputDirectory, "output.mkv");
        string targetPath = Path.Combine(outputDirectory, $"{mediaTitle}.mkv");

        if (storage.Exists(sourcePath) && sourcePath != targetPath)
        {
            storage.Delete(targetPath);
            storage.Move(sourcePath, targetPath);
        }

        return Task.CompletedTask;
    }

    public string[] GetOutputSubdirectories(OutputPlan plan) => [];
}
