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
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Data.Plugins;

/// <summary>
/// The exact ffmpeg command lines <see cref="PluginAudioTools" /> runs, kept
/// apart from the decisions around them. Every argument here is asserted on
/// in the tests: a plugin's filter graph is the one thing the host cannot
/// re-derive from the outcome, so the command has to be readable on its own
/// rather than assembled in the middle of a method that also resolves paths,
/// takes a lock and talks to the database.
/// </summary>
internal static class PluginAudioArguments
{
    /// <summary>
    /// One filter chain over one input, decoded and thrown away: the plugin
    /// is after what the filters print, not after a file.
    /// <para>
    /// A complex graph also maps the input to the null muxer, because a
    /// <c>-filter_complex</c> whose output pads nothing consumes makes ffmpeg
    /// refuse to run at all.
    /// </para>
    /// <para>
    /// The graph goes on the command line or through a file, as
    /// <see cref="PluginGraphArgument" /> decides.
    /// </para>
    /// </summary>
    internal static string[] FilterGraph(
        string inputPath,
        PluginGraphArgument graph,
        bool complex
    ) =>
        complex switch
        {
            true =>
            [
                "-nostdin",
                "-i",
                inputPath,
                "-vn",
                "-sn",
                "-dn",
                .. graph.Arguments("filter_complex"),
                "-map",
                "0:a",
                "-f",
                "null",
                "-",
            ],
            false =>
            [
                "-nostdin",
                "-i",
                inputPath,
                "-vn",
                "-sn",
                "-dn",
                .. graph.Arguments("af"),
                "-f",
                "null",
                "-",
            ],
        };

    /// <summary>
    /// Two stems in one pass, with Spleeter or RoFormer: the filter has two
    /// output pads, vocals first, and each is encoded to its own Opus file. 160 kbit/s at 48 kHz
    /// because a stem is an intermediate a transition is rendered from, not
    /// something a listener ever hears on its own.
    /// </summary>
    /// <param name="windowArguments">
    /// Empty for full coverage; otherwise the <c>-t</c> or <c>-ss</c> pair.
    /// They go BEFORE <c>-i</c>, as input options. In ffmpeg's grammar an
    /// option binds to the next file named after it, so a window placed after
    /// the input would apply to the first output alone: the vocals stem would
    /// be the window and the accompaniment stem the whole track, while both
    /// were registered with the same window milliseconds. As an input option
    /// it trims the decoded stream instead, so both output pads see the same
    /// audio and stemsplit never separates seconds that are thrown away
    /// afterwards. Input <c>-ss</c> still decodes up to the exact point
    /// (accurate seek is the default), so the registered window milliseconds
    /// stay true to the samples.
    /// </param>
    /// <param name="sourceOptions">
    /// The filter's source, <see cref="StemsplitSource.Options" />: the
    /// Spleeter model, or a RoFormer preset.
    /// </param>
    internal static string[] StemSplit(
        string inputPath,
        IReadOnlyList<string> windowArguments,
        string sourceOptions,
        string vocalsPath,
        string accompanimentPath
    ) =>
        [
            "-nostdin",
            // Progress on stdout, one key=value block per update, terminated by
            // its own "progress=end" line once every output is written and
            // closed. PluginAudioTools watches for that line to work around a
            // libgomp exit-teardown deadlock in this ffmpeg build - see the
            // comment on PluginAudioTools.RunFfmpegAsync. -stats_period keeps
            // those updates five seconds apart instead of ffmpeg's default,
            // so a long split doesn't grow the stdout buffer ten times faster
            // than it needs to.
            "-nostats",
            "-progress",
            "pipe:1",
            "-stats_period",
            "5",
            .. windowArguments,
            "-i",
            inputPath,
            "-vn",
            "-sn",
            "-dn",
            "-filter_complex",
            $"[0:a]stemsplit={sourceOptions}[voc][acc]",
            "-map",
            "[voc]",
            "-c:a",
            "libopus",
            "-b:a",
            "160k",
            "-ar",
            "48000",
            vocalsPath,
            "-map",
            "[acc]",
            "-c:a",
            "libopus",
            "-b:a",
            "160k",
            "-ar",
            "48000",
            accompanimentPath,
        ];

    /// <summary>
    /// One complex graph over one or more inputs, each labelled output pad
    /// encoded to a file of its own.
    /// <para>
    /// Progress goes to stdout the way it does for <see cref="StemSplit" />,
    /// and for the same two reasons: its closing "progress=end" is what ends
    /// a run that finished its files but hangs at exit, and its position is
    /// what a stall limit judges the run by.
    /// </para>
    /// <para>
    /// A window goes BEFORE its own <c>-i</c>, as an input option, for the
    /// reason given on <see cref="StemSplit" />: placed after the inputs it
    /// would bind to the first output alone. Each output is closed by its
    /// path, so the codec options written before it bind to that file and
    /// no other. The graph goes on the command line or through a file, as
    /// <see cref="PluginGraphArgument" /> decides.
    /// </para>
    /// </summary>
    internal static string[] Render(
        IReadOnlyList<PluginAudioRenderInput> inputs,
        PluginGraphArgument graph,
        IReadOnlyList<PluginAudioRenderTarget> outputs
    )
    {
        List<string> arguments =
        [
            "-nostdin",
            "-nostats",
            "-progress",
            "pipe:1",
            "-stats_period",
            "5",
        ];

        foreach (PluginAudioRenderInput input in inputs)
        {
            if (input.Start is { } start)
                arguments.AddRange(["-ss", Seconds(start.TotalSeconds)]);

            if (input.Duration is { } duration)
                arguments.AddRange(["-t", Seconds(duration.TotalSeconds)]);

            arguments.AddRange(["-i", input.Path]);
        }

        arguments.AddRange(["-vn", "-sn", "-dn", .. graph.Arguments("filter_complex")]);

        foreach (PluginAudioRenderTarget output in outputs)
        {
            arguments.AddRange(["-map", $"[{output.Pad}]", "-c:a", Encoder(output.Codec)]);

            if (output.BitrateKbps is { } bitrate)
                arguments.AddRange(["-b:a", $"{bitrate.ToString(CultureInfo.InvariantCulture)}k"]);

            if (output.SampleRate is { } sampleRate)
                arguments.AddRange(["-ar", sampleRate.ToString(CultureInfo.InvariantCulture)]);

            arguments.Add(output.TempPath);
        }

        return [.. arguments];
    }

    /// <summary>
    /// The ffmpeg encoder behind each codec. WAV is 16-bit PCM, the one form
    /// of it every tool opens.
    /// </summary>
    internal static string Encoder(PluginAudioCodec codec) =>
        codec switch
        {
            PluginAudioCodec.Opus => "libopus",
            PluginAudioCodec.Flac => "flac",
            _ => "pcm_s16le",
        };

    /// <summary>Seconds as ffmpeg reads them: invariant, and no decimal tail when there is none.</summary>
    internal static string Seconds(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// The build token out of ffmpeg's own banner - the first line it writes
    /// to stderr, <c>ffmpeg version 9.0-NoMercy-MediaServer …</c>. It goes
    /// into every stem's producer version, so a model or binary upgrade can
    /// be spotted the way an analyzer upgrade is; "unknown" when the banner
    /// was not what it usually is, which is still better than no marker.
    /// </summary>
    internal static string FfmpegVersion(string? bannerLine)
    {
        const string prefix = "ffmpeg version ";

        if (bannerLine is null || !bannerLine.StartsWith(prefix, StringComparison.Ordinal))
        {
            return "unknown";
        }

        string token = bannerLine[prefix.Length..].Split(' ')[0].Trim();
        return token.Length switch
        {
            0 => "unknown",
            _ => token,
        };
    }
}
