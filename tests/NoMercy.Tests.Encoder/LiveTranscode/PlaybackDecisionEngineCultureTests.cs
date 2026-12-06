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
using NoMercy.Encoder.LiveTranscode;

namespace NoMercy.Tests.Encoder.LiveTranscode;

public class PlaybackDecisionEngineCultureTests
{
    [Theory]
    [InlineData("nl-NL")]
    [InlineData("fr-FR")]
    public void Decide_FramerateTooHigh_ReasonKeepsPeriodDecimalUnderCommaCulture(string culture)
    {
        CultureInfo previousCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new(culture);

            VideoStreamInfo video = new(
                Index: 0,
                Codec: "h264",
                Width: 1920,
                Height: 1080,
                FrameRate: 59.94,
                BitDepth: 8,
                PixelFormat: "yuv420p",
                ColorPrimaries: "bt709",
                ColorTransfer: "bt709",
                ColorSpace: "bt709",
                IsDefault: true,
                BitRateKbps: 8000
            );
            MediaInfo media = new(
                FilePath: "/media/test.file",
                Format: "matroska",
                Duration: TimeSpan.FromMinutes(90),
                OverallBitRateKbps: 10000,
                FileSizeBytes: 1_000_000_000L,
                VideoStreams: [video],
                AudioStreams: [],
                SubtitleStreams: [],
                Chapters: []
            );
            ClientCapabilities client = new(
                Video:
                [
                    new(
                        Codec: VideoCodecType.H264,
                        Profiles: [],
                        MaxBitDepth: 10,
                        MaxWidth: 3840,
                        MaxHeight: 2160,
                        MaxFramerate: 30,
                        HdrFormats: [],
                        MaxBitrateKbps: 0
                    ),
                ]
            );

            PlaybackDecision decision = new PlaybackDecisionEngine().Decide(media, client);

            decision
                .Reason.Should()
                .Be("Framerate 59.94fps exceeds client's h264 decoder max 30fps");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
        }
    }
}
