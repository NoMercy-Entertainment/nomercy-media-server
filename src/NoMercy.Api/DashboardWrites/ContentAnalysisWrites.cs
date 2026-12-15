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

using NoMercy.Data.Services;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.ContentAnalysis;
using NoMercy.Encoder.Subtitles;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The probes of the content analysis page, over the same service as the old content-analysis routes and with their messages.</summary>
public sealed class ContentAnalysisWrites(
    ContentAnalysisService service,
    ISubtitleOcrEngine? ocrEngine = null,
    IWhisperTranscriber? whisperTranscriber = null
) : IContentAnalysisRuns
{
    public const string NoFile = "Video file not found";

    public async Task<WriteResult<string>> Crop(Ulid videoFileId, CancellationToken ct)
    {
        ContentAnalysisService.CropOutcome outcome = await service.DetectCropAsync(videoFileId, ct);

        return Refusal(outcome.NotFound, outcome.SourceMissingPath, outcome.ErrorMessage, "Crop detection failed")
            ?? Found(CropLine(outcome.Result!));
    }

    public async Task<WriteResult<string>> Ocr(Ulid videoFileId, int streamIndex, string language, CancellationToken ct)
    {
        if (ocrEngine is null)
            return Failed("Subtitle OCR engine is not registered on this build");

        ContentAnalysisService.OcrOutcome outcome = await service.OcrBitmapSubtitleAsync(
            videoFileId,
            streamIndex,
            language,
            SubtitleCodecType.WebVtt,
            ct
        );

        return Refusal(outcome.NotFound, outcome.SourceMissingPath, outcome.ErrorMessage, "OCR failed")
            ?? Found(TrackLine(outcome.Track!));
    }

    public async Task<WriteResult<string>> Transcribe(
        Ulid videoFileId,
        string language,
        bool translateToEnglish,
        CancellationToken ct
    )
    {
        if (whisperTranscriber is null)
            return Failed("Whisper transcriber is not registered on this build");

        ContentAnalysisService.WhisperOutcome outcome = await service.TranscribeAsync(
            videoFileId,
            audioStreamIndex: 0,
            language: language,
            modelSize: WhisperModelSize.LargeV3,
            translateToEnglish: translateToEnglish,
            progress: null,
            ct: ct
        );

        return Refusal(outcome.NotFound, outcome.SourceMissingPath, outcome.ErrorMessage, "Transcription failed")
            ?? Found(TrackLine(outcome.Track!));
    }

    public async Task<WriteResult<string>> QueueIntro(int seasonId, CancellationToken ct)
    {
        ContentAnalysisService.SeasonAnalysisRequest request =
            await service.QueueSegmentAnalysisForSeasonAsync(seasonId, ct);

        return request.Queued switch
        {
            true => Found($"Queued {request.EpisodesFound} episodes"),
            false => WriteResult<string>.Refused(WriteStatus.BadRequest, "The season has no encoded episodes"),
        };
    }

    private static WriteResult<string>? Refusal(bool notFound, string? missingPath, string? error, string failure)
    {
        if (notFound)
            return WriteResult<string>.Refused(WriteStatus.NotFound, NoFile);
        if (missingPath is not null)
            return WriteResult<string>.Refused(WriteStatus.NotFound, $"Source file missing on disk: {missingPath}");

        return error switch
        {
            null => null,
            _ => Failed($"{failure}: {error}"),
        };
    }

    private static WriteResult<string> Failed(string message) =>
        WriteResult<string>.Refused(WriteStatus.Failed, message);

    private static WriteResult<string> Found(string line) => WriteResult<string>.Done(line, line);

    private static string CropLine(CropResult result) =>
        result.ShouldCrop switch
        {
            true => $"Crop to {result.Width}x{result.Height} at {result.X},{result.Y}",
            false => "No bars found",
        };

    private static string TrackLine(SubtitleTrack track) => $"{track.CueCount} cues in {track.FilePath}";
}
