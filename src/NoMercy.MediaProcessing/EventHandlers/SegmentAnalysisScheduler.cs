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
            if (evt.EpisodeId is { } episodeId)
            {
                int? seasonId = await context
                    .Episodes.AsNoTracking()
                    .Where(e => e.Id == episodeId && e.VideoFiles.Any())
                    .Select(e => (int?)e.SeasonId)
                    .FirstOrDefaultAsync(ct);
                if (seasonId is not null)
                {
                    await state.ResetFailuresAsync(
                        SegmentAnalysisTarget.Season,
                        seasonId.Value,
                        ct
                    );
                    Dictionary<int, string> titles = await SeasonTitlesAsync(
                        context,
                        [seasonId.Value],
                        ct
                    );
                    Dispatch(
                        SegmentAnalysisJob.ForSeason(
                            seasonId.Value,
                            titles.GetValueOrDefault(seasonId.Value, string.Empty)
                        )
                    );
                }
            }

            if (evt.MovieId is { } movieId)
            {
                string? movieTitle = await context
                    .Movies.AsNoTracking()
                    .Where(m => m.Id == movieId && m.VideoFiles.Any())
                    .Select(m => m.Title)
                    .FirstOrDefaultAsync(ct);
                if (movieTitle is not null)
                {
                    await state.ResetFailuresAsync(SegmentAnalysisTarget.Movie, movieId, ct);
                    Dispatch(SegmentAnalysisJob.ForMovie(movieId, movieTitle));
                }
            }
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

    /// <summary>"Show, season N" for the tasks panel.</summary>
    private static async Task<Dictionary<int, string>> SeasonTitlesAsync(
        MediaContext context,
        List<int> seasonIds,
        CancellationToken ct
    )
    {
        var rows = await context
            .Seasons.AsNoTracking()
            .Where(s => seasonIds.Contains(s.Id))
            .Select(s => new
            {
                s.Id,
                Show = s.Tv.Title,
                s.SeasonNumber,
            })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => $"{r.Show}, season {r.SeasonNumber}");
    }

    private void Dispatch(SegmentAnalysisJob job) =>
        dispatcher.Dispatch(job, job.QueueName, job.Priority);
}
