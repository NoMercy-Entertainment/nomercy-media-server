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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Queries.Segments;
using NoMercy.Encoder.Composition;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.MediaProcessing.Jobs.SegmentJobs;
using NoMercy.MediaProcessing.Segments;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.MediaProcessing.EventHandlers;

/// <summary>
/// Queues the intro / credits / end-of-content analysis (#598): after an encode
/// the item's season (or the movie) is analyzed. A library scan queues nothing.
/// A new encode clears the item's failures: its files changed. The queue
/// keeps one copy of an identical pending job, and the analysis job sits below
/// encodes on the encoder queue, so a season encoded in one batch is analysed
/// once, after its last episode.
/// <para>Opt-out: <see cref="EncoderOptions.EnableIntroDetectSubscriber"/> = false.</para>
/// </summary>
public sealed class SegmentAnalysisScheduler(
    IEventBus eventBus,
    IDbContextFactory<MediaContext> contextFactory,
    IJobDispatcher dispatcher,
    ISegmentAnalysisState state,
    EncoderOptions options,
    ILogger<SegmentAnalysisScheduler> logger
) : IHostedService
{
    private readonly List<IDisposable> _subscriptions = [];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.EnableIntroDetectSubscriber)
        {
            logger.LogInformation("Segment analysis is switched off");
            return Task.CompletedTask;
        }

        _subscriptions.Add(eventBus.Subscribe<EncodingCompletedEvent>(OnEncodingCompletedAsync));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (IDisposable subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();
        return Task.CompletedTask;
    }

    /// <summary>
    /// The encode names what it produced: an episode (its season is analysed
    /// again) or a movie. A music encode names neither and queues nothing.
    /// </summary>
    internal async Task OnEncodingCompletedAsync(EncodingCompletedEvent evt, CancellationToken ct)
    {
        if (evt.EpisodeId is null && evt.MovieId is null)
            return;

        try
        {
            await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
            if (evt.EpisodeId is int episodeId)
                await ScheduleSeasonAsync(context, episodeId, ct);
            if (evt.MovieId is { } movieId)
                await ScheduleMovieAsync(context, movieId, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                ex,
                "Segment analysis: could not queue after encode {JobId}",
                evt.JobId
            );
        }
    }

    private async Task ScheduleSeasonAsync(
        MediaContext context,
        int episodeId,
        CancellationToken ct
    )
    {
        int? seasonId = await SegmentAnalysisQueries.FindEncodedEpisodeSeasonAsync(
            context,
            episodeId,
            ct
        );
        if (seasonId is not int id)
            return;

        await state.ResetFailuresAsync(SegmentAnalysisTarget.Season, id, ct);
        Dictionary<int, string> titles = await SegmentAnalysisQueries.SeasonTitlesAsync(
            context,
            [id],
            ct
        );
        Dispatch(SegmentAnalysisJob.ForSeason(id, titles.GetValueOrDefault(id, string.Empty)));
    }

    private async Task ScheduleMovieAsync(MediaContext context, int movieId, CancellationToken ct)
    {
        string? title = await SegmentAnalysisQueries.FindEncodedMovieTitleAsync(
            context,
            movieId,
            ct
        );
        if (title is null)
            return;

        await state.ResetFailuresAsync(SegmentAnalysisTarget.Movie, movieId, ct);
        Dispatch(SegmentAnalysisJob.ForMovie(movieId, title));
    }

    private void Dispatch(SegmentAnalysisJob job) =>
        dispatcher.Dispatch(job, job.QueueName, job.Priority);
}
