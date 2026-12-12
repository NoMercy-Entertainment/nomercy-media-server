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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Segments;
using NoMercy.NmSystem.Monitoring;

namespace NoMercy.MediaProcessing.Segments;

/// <summary>
/// One pass after boot: every season and movie that has analysis segments but no
/// stored chapters gets its chapters.vtt written from those segments. It reads
/// the database and writes files only (no ffmpeg, no queue job); the next item
/// scan stores the chapters in the database.
/// <para>
/// It never blocks boot: it waits for the host to report started, then a grace
/// period so startup work goes first, then for playback to go idle.
/// </para>
/// </summary>
public sealed class AnalysisChaptersStartupService(
    IHostApplicationLifetime lifetime,
    IDbContextFactory<MediaContext> contextFactory,
    IServiceScopeFactory scopeFactory,
    MediaActivityMonitor activityMonitor,
    ILogger<AnalysisChaptersStartupService> logger,
    TimeSpan? initialGrace = null
) : BackgroundService
{
    internal static readonly TimeSpan DefaultInitialGrace = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan MaxPlaybackWait = TimeSpan.FromMinutes(10);
    private const string EmptyJsonValue = "null";
    private const string EmptyJsonList = "[]";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await WaitForApplicationStartedAsync(stoppingToken);
            await Task.Delay(initialGrace ?? DefaultInitialGrace, stoppingToken);
            await activityMonitor.WaitForIdleAsync(MaxPlaybackWait, stoppingToken);
            int written = await PassAsync(stoppingToken);
            logger.LogInformation(
                "Chapters from analysis: {Written} chapters.vtt written at startup",
                written
            );
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Startup chapters from analysis failed");
        }
    }

    internal async Task<int> PassAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<int> seasons = await context
            .VideoFiles.AsNoTracking()
            .Where(vf =>
                vf.EpisodeId != null
                && (
                    vf.Metadata == null
                    || vf.Metadata._chapters == null
                    || vf.Metadata._chapters == ""
                    || vf.Metadata._chapters == EmptyJsonValue
                    || vf.Metadata._chapters == EmptyJsonList
                )
                && context.ContentSegments.Any(cs =>
                    cs.EpisodeId == vf.EpisodeId && cs.Source == ContentSegmentSource.Analysis
                )
            )
            .Select(vf => vf.Episode!.SeasonId)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync(ct);

        List<int> movies = await context
            .VideoFiles.AsNoTracking()
            .Where(vf =>
                vf.MovieId != null
                && (
                    vf.Metadata == null
                    || vf.Metadata._chapters == null
                    || vf.Metadata._chapters == ""
                    || vf.Metadata._chapters == EmptyJsonValue
                    || vf.Metadata._chapters == EmptyJsonList
                )
                && context.ContentSegments.Any(cs =>
                    cs.MovieId == vf.MovieId && cs.Source == ContentSegmentSource.Analysis
                )
            )
            .Select(vf => vf.MovieId!.Value)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync(ct);

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IAnalysisChapterPublisher publisher =
            scope.ServiceProvider.GetRequiredService<IAnalysisChapterPublisher>();

        int written = 0;
        foreach (int seasonId in seasons)
            written += await publisher.PublishSeasonAsync(seasonId, ct);
        foreach (int movieId in movies)
            written += await publisher.PublishMovieAsync(movieId, ct);
        return written;
    }

    private async Task WaitForApplicationStartedAsync(CancellationToken ct)
    {
        if (lifetime.ApplicationStarted.IsCancellationRequested)
            return;

        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using CancellationTokenRegistration startedRegistration =
            lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await using CancellationTokenRegistration cancelRegistration = ct.Register(() =>
            started.TrySetCanceled(ct)
        );
        await started.Task;
    }
}
