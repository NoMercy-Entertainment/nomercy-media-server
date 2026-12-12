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
using Microsoft.Extensions.Logging;
using NoMercy.Encoder.ContentAnalysis.Segments;
using NoMercy.Encoder.ContentAnalysis.Segments.Probes;

namespace NoMercy.MediaProcessing.Segments;

/// <inheritdoc />
public sealed class SegmentAnalysisService(
    ISegmentSourceResolver resolver,
    ISeasonSegmentPipeline pipeline,
    ISegmentAnalysisWriter writer,
    IAnalysisChapterPublisher chapters,
    ILogger<SegmentAnalysisService> logger
) : ISegmentAnalysisService
{
    public async Task<SegmentAnalysisOutcome> AnalyseSeasonAsync(int seasonId, CancellationToken ct)
    {
        List<ResolvedSegmentSource> sources = await resolver.ResolveSeasonAsync(seasonId, ct);
        if (sources.Count == 0)
        {
            logger.LogDebug(
                "Segment analysis: season {SeasonId} has no readable encoded episodes",
                seasonId
            );
            return SegmentAnalysisOutcome.NoSources;
        }

        Dictionary<string, int> episodeByKey = sources.ToDictionary(
            s => Key(s.EpisodeId!.Value),
            s => s.EpisodeId!.Value
        );
        IReadOnlyList<EpisodeSegments> answers = await pipeline.AnalyseAsync(
            [
                .. sources.Select(s => new SegmentAnalysisInput(
                    Key(s.EpisodeId!.Value),
                    s.Source,
                    s.DurationSeconds
                )),
            ],
            ct
        );

        if (answers.Count == 0)
        {
            logger.LogWarning(
                "Segment analysis: season {SeasonId}, no episode of {Count} could be measured",
                seasonId,
                sources.Count
            );
            return SegmentAnalysisOutcome.NothingMeasured;
        }

        List<AnalysedItem> items =
        [
            .. answers.Select(a => new AnalysedItem(episodeByKey[a.Key], null, a)),
        ];
        await writer.WriteAsync(items, ct);
        await PublishChaptersAsync(
            [
                .. sources.Join(
                    answers,
                    s => Key(s.EpisodeId!.Value),
                    a => a.Key,
                    (s, a) => s with { DurationSeconds = a.DurationSeconds }
                ),
            ],
            ct
        );
        logger.LogInformation(
            "Segment analysis: season {SeasonId}, {Count} of {Sources} episode(s) stored",
            seasonId,
            items.Count,
            sources.Count
        );
        return (items.Count < sources.Count) switch
        {
            true => SegmentAnalysisOutcome.PartlyMeasured,
            false => SegmentAnalysisOutcome.Analysed,
        };
    }

    public async Task<SegmentAnalysisOutcome> AnalyseMovieAsync(int movieId, CancellationToken ct)
    {
        ResolvedSegmentSource? source = await resolver.ResolveMovieAsync(movieId, ct);
        if (source is null)
            return SegmentAnalysisOutcome.NoSources;

        IReadOnlyList<EpisodeSegments> answers = await pipeline.AnalyseAsync(
            [new SegmentAnalysisInput(Key(movieId), source.Source, source.DurationSeconds)],
            ct
        );
        if (answers.Count == 0)
            return SegmentAnalysisOutcome.NothingMeasured;

        await writer.WriteAsync([new AnalysedItem(null, movieId, answers[0])], ct);
        await PublishChaptersAsync(
            [source with { DurationSeconds = answers[0].DurationSeconds }],
            ct
        );
        return SegmentAnalysisOutcome.Analysed;
    }

    // The analysis result is stored by now: a chapters failure never fails it.
    private async Task PublishChaptersAsync(
        IReadOnlyList<ResolvedSegmentSource> sources,
        CancellationToken ct
    )
    {
        try
        {
            await chapters.PublishAsync(sources, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Segment analysis: the chapters.vtt could not be written");
        }
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
