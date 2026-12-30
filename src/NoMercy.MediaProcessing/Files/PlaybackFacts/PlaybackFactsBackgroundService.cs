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

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NoMercy.Encoder.Startup;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.NmSystem.Monitoring;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>
/// Probes the library files whose playback facts are missing, one at a time, and rests while
/// something plays, something encodes or the server is paused.
/// </summary>
public sealed class PlaybackFactsBackgroundService(
    IPlaybackFactsStore store,
    PlaybackFactsProbe probe,
    PlaybackFactsSchedule schedule,
    IServerPhaseTracker phaseTracker,
    IBackgroundPause backgroundPause,
    IEncoderActivityProbe encoderActivity,
    MediaActivityMonitor playback,
    ILogger<PlaybackFactsBackgroundService> logger
) : BackgroundService
{
    // One try per file and start, unless a scan changed the file since.
    private readonly HashSet<UnprobedFile> _tried = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await phaseTracker.WhenReachedAsync(BootStage.Binaries, stoppingToken);
            await Task.Delay(schedule.StartDelay, stoppingToken);
            BackgroundWork.MarkFlow(backgroundPause, stoppingToken);
            while (true)
            {
                await SweepAsync(stoppingToken);
                await backgroundPause.DelayAsync(schedule.SweepDelay, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server stops. The next start goes on with the files that are left.
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        await LinkNewTracksAsync(ct);
        await WaitUntilIdleAsync(ct);
        List<UnprobedFile> files = await store.ListUnprobedAsync(ct);
        int saved = 0;
        foreach (UnprobedFile file in files.Where(_tried.Add))
        {
            await WaitUntilIdleAsync(ct);
            if (await TryProbeAsync(file, ct))
                saved++;
        }

        if (saved > 0)
            logger.LogInformation("Playback facts: probed {Count} files", saved);
    }

    // In parts, so a large music library does not write while someone starts to listen.
    private async Task LinkNewTracksAsync(CancellationToken ct)
    {
        foreach (Guid[] part in (await store.ListTracksWithoutRowAsync(ct)).Chunk(100))
        {
            await WaitUntilIdleAsync(ct);
            await store.LinkTracksAsync(part, ct);
        }
    }

    private async Task WaitUntilIdleAsync(CancellationToken ct)
    {
        await backgroundPause.WaitWhilePausedAsync(ct);
        while (playback.IsActive || encoderActivity.IsBusy)
            await backgroundPause.DelayAsync(schedule.BusyDelay, ct);
    }

    private async Task<bool> ProbeAndSaveAsync(UnprobedFile unprobed, CancellationToken timeout)
    {
        if (await store.FindAsync(unprobed.MetadataId, timeout) is not { } file)
            return false;

        if (await ProbeWhileIdleAsync(file, timeout) is { } facts)
            return await store.SaveAsync(file, facts, timeout);

        logger.LogInformation(
            "Playback facts: {MetadataId} is remote, too large to copy for a probe, and not served",
            unprobed.MetadataId
        );
        return false;
    }

    private async Task<ProbedFacts?> ProbeWhileIdleAsync(
        PlaybackFactsFile file,
        CancellationToken timeout
    )
    {
        using CancellationTokenSource probing = CancellationTokenSource.CreateLinkedTokenSource(
            timeout
        );
        Task watching = CancelWhenPlaybackStartsAsync(probing);
        try
        {
            return await probe.ProbeAsync(file, probing.Token);
        }
        finally
        {
            await probing.CancelAsync();
            await watching;
        }
    }

    private async Task CancelWhenPlaybackStartsAsync(CancellationTokenSource probing)
    {
        try
        {
            while (!playback.IsActive)
                await Task.Delay(schedule.PlaybackCheckDelay, probing.Token);
            await probing.CancelAsync();
        }
        catch (OperationCanceledException)
        {
            // The probe ended first.
        }
    }

    private async Task<bool> TryProbeAsync(UnprobedFile unprobed, CancellationToken ct)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(schedule.FileTimeout);
        try
        {
            return await ProbeAndSaveAsync(unprobed, timeout.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
            when (playback.IsActive && !timeout.IsCancellationRequested)
        {
            _tried.Remove(unprobed);
            logger.LogDebug(
                "Playback facts: the probe of {MetadataId} stopped for playback",
                unprobed.MetadataId
            );
            return false;
        }
        catch (Exception exception)
        {
            // One unreadable file must not stop the others; it plays as it did without facts.
            logger.LogWarning(
                exception,
                "Playback facts: {MetadataId} could not be probed; it is tried again at the next start",
                unprobed.MetadataId
            );
            return false;
        }
    }
}
