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

using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Commands;
using NoMercy.Encoder.Output;
using NoMercy.Encoder.Pipeline;
using NoMercy.Encoder.Pipeline.Stages;
using NoMercy.Encoder.Profiles;
using NoMercy.Tests.Encoder.Storage;

namespace NoMercy.Tests.Encoder.Output;

/// <summary>
/// The ffmpeg command a music preset gives for one source file: a music file keeps
/// the sample rate of its source unless the codec of a lossy preset cannot.
/// </summary>
public class MusicPresetCommandTests
{
    private const string Flac = "Music FLAC Lossless";
    private const string Aac = "Music AAC 256k";
    private const string Mp3 = "Music MP3 320k";

    [Theory]
    [InlineData(Flac)]
    [InlineData(Aac)]
    [InlineData(Mp3)]
    public void SeededMusicPreset_Seeded_KeepsTheSourceRate(string preset)
    {
        Preset(preset).Audio[0].SampleRateHz.Should().Be(0);
    }

    [Theory]
    [InlineData(Flac, 44100)]
    [InlineData(Flac, 192000)]
    [InlineData(Aac, 44100)]
    [InlineData(Aac, 48000)]
    [InlineData(Mp3, 32000)]
    [InlineData(Mp3, 48000)]
    public void Command_SourceRateTheCodecTakes_HasNoResample(string preset, int sourceRate)
    {
        string[] arguments = Arguments(Preset(preset), sourceRate, sourceChannels: 2);

        arguments.Should().NotContain("-ar");
    }

    [Theory]
    [InlineData(Aac, 88200, "44100")]
    [InlineData(Aac, 96000, "48000")]
    [InlineData(Aac, 176400, "44100")]
    [InlineData(Aac, 192000, "48000")]
    [InlineData(Mp3, 88200, "44100")]
    [InlineData(Mp3, 96000, "48000")]
    [InlineData(Mp3, 176400, "44100")]
    [InlineData(Mp3, 192000, "48000")]
    public void Command_LossyPresetAbove48Khz_UsesTheRateOfTheSameFamily(
        string preset,
        int sourceRate,
        string expectedRate
    )
    {
        string[] arguments = Arguments(Preset(preset), sourceRate, sourceChannels: 2);

        arguments.Should().ContainInConsecutiveOrder("-ar", expectedRate);
    }

    [Theory]
    [InlineData(Aac)]
    [InlineData(Mp3)]
    public void Command_LossyPresetWithSurroundSource_MakesStereo(string preset)
    {
        string[] arguments = Arguments(Preset(preset), sourceRate: 48000, sourceChannels: 6);

        arguments.Should().ContainInConsecutiveOrder("-ac", "2");
    }

    [Theory]
    [InlineData(Aac, 1)]
    [InlineData(Aac, 2)]
    [InlineData(Flac, 6)]
    public void Command_SourceChannelsThePresetKeeps_HasNoChannelChange(
        string preset,
        int sourceChannels
    )
    {
        string[] arguments = Arguments(Preset(preset), sourceRate: 48000, sourceChannels);

        arguments.Should().NotContain("-ac");
    }

    // A single-file output never applied these two values; a preset a user made
    // must keep giving the same file.
    [Fact]
    public void Command_UserPresetThatNamesARate_IsUnchanged()
    {
        EncodingProfile builtin = Preset(Flac);
        EncodingProfile userPreset = builtin with
        {
            Audio = [builtin.Audio[0] with { SampleRateHz = 48000, Channels = 2 }],
        };

        string[] arguments = Arguments(userPreset, sourceRate: 44100, sourceChannels: 6);

        arguments.Should().NotContain("-ar").And.NotContain("-ac");
    }

    [Fact]
    public void HlsCommand_RateZero_HasNoResample()
    {
        EncodingProfile builtin = Preset(Aac);
        EncodingProfile hls = builtin with
        {
            Container = Container.AudioHlsTs,
            Audio = [builtin.Audio[0] with { SampleRateHz = 0 }],
        };

        string[] arguments = Arguments(hls, sourceRate: 44100, sourceChannels: 2);

        arguments.Should().NotContain("-ar");
    }

    private static EncodingProfile Preset(string name) =>
        BuiltinPresets.All().Single(preset => preset.Name == name);

    private static string[] Arguments(EncodingProfile profile, int sourceRate, int sourceChannels)
    {
        AudioStreamInfo source = new(
            Index: 0,
            Codec: "flac",
            Channels: sourceChannels,
            SampleRate: sourceRate,
            BitRateKbps: 1000,
            Language: null,
            IsDefault: true,
            IsForced: false
        );
        MediaInfo media = new(
            FilePath: "/music/track.flac",
            Format: "flac",
            Duration: TimeSpan.FromMinutes(3),
            OverallBitRateKbps: 1000,
            FileSizeBytes: 1,
            VideoStreams: [],
            AudioStreams: [source],
            SubtitleStreams: [],
            Chapters: []
        );
        (IOutputStrategy strategy, OutputFormat format) = Strategy(profile.Container);
        OutputPlan plan = new(
            Format: format,
            VideoOutputs: [],
            AudioOutputs: AudioPlanBuilder.Build(profile, media),
            SubtitleOutputs: [],
            Thumbnails: null
        );

        FfmpegCommandBuilder builder = new();
        builder.AddInput(new(media.FilePath));
        strategy.ConfigureOutput(builder, plan, "/out");

        return [.. builder.Build("ffmpeg").Arguments];
    }

    private static (IOutputStrategy Strategy, OutputFormat Format) Strategy(Container container) =>
        container switch
        {
            Container.Flac => (
                new FlacOutputStrategy(TestStorageFactory.CreateLocal()),
                OutputFormat.Flac
            ),
            Container.Mp3 => (
                new Mp3OutputStrategy(TestStorageFactory.CreateLocal()),
                OutputFormat.Mp3
            ),
            Container.Aac => (
                new Mp4OutputStrategy(TestStorageFactory.CreateLocal()),
                OutputFormat.Mp4
            ),
            _ => (new AudioHlsOutputStrategy(), OutputFormat.AudioHls),
        };
}
