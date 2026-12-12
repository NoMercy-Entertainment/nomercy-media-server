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
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Segments;
using NoMercy.MediaProcessing.Files;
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

        List<ItemChapters> episodeRows = await context
            .VideoFiles.AsNoTracking()
            .Where(vf =>
                vf.EpisodeId != null
                && context.ContentSegments.Any(cs =>
                    cs.EpisodeId == vf.EpisodeId && cs.Source == ContentSegmentSource.Analysis
                )
            )
            .Select(vf => new ItemChapters(
                vf.Episode!.SeasonId,
                vf.Metadata == null ? null : vf.Metadata._chapters
            ))
            .ToListAsync(ct);
        List<int> seasons =
        [
            .. episodeRows
                .Where(r => NeedsChapters(r.Chapters))
                .Select(r => r.Id)
                .Distinct()
                .Order(),
        ];

        List<ItemChapters> movieRows = await context
            .VideoFiles.AsNoTracking()
            .Where(vf =>
                vf.MovieId != null
                && context.ContentSegments.Any(cs =>
                    cs.MovieId == vf.MovieId && cs.Source == ContentSegmentSource.Analysis
                )
            )
            .Select(vf => new ItemChapters(
                vf.MovieId!.Value,
                vf.Metadata == null ? null : vf.Metadata._chapters
            ))
            .ToListAsync(ct);
        List<int> movies =
        [
            .. movieRows.Where(r => NeedsChapters(r.Chapters)).Select(r => r.Id).Distinct().Order(),
        ];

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

    private sealed record ItemChapters(int Id, string? Chapters);

    // Missing (null, empty) or broken (unnamed, point marker, unreadable) stored chapters.
    private static bool NeedsChapters(string? stored)
    {
        if (
            string.IsNullOrWhiteSpace(stored)
            || stored == EmptyJsonValue
            || stored == EmptyJsonList
        )
            return true;

        try
        {
            List<IChapter>? chapters = new Metadata { _chapters = stored }.Chapters;
            return chapters is null || FileManager.IsUnnamedChapterList(chapters);
        }
        catch (JsonException)
        {
            return true;
        }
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
