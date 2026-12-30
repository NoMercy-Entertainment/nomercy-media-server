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

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>
/// Probes the one file that a viewer asks about now and stores its facts. The reading goes on
/// when the caller stops waiting, so the next request has the facts.
/// </summary>
public sealed class AskedFileProbe(
    IPlaybackFactsStore store,
    PlaybackFactsProbe probe,
    PlaybackFactsSchedule schedule,
    ILogger<AskedFileProbe> logger
) : IDisposable
{
    private readonly ConcurrentDictionary<Ulid, Lazy<Task<ProbedFacts?>>> _running = new();
    private readonly CancellationTokenSource _stopped = new();

    public TimeSpan TimeLimit => schedule.AskedFileTimeout;

    /// <returns>Null when the file could not be probed within <see cref="TimeLimit"/>.</returns>
    public Task<ProbedFacts?> ProbeAsync(Ulid metadataId) =>
        _running
            .GetOrAdd(metadataId, id => new(() => ProbeAndStoreAsync(id, _stopped.Token)))
            .Value;

    public void Dispose()
    {
        _stopped.Cancel();
        _stopped.Dispose();
    }

    private async Task<ProbedFacts?> ProbeAndStoreAsync(Ulid metadataId, CancellationToken stopped)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(
            stopped
        );
        limit.CancelAfter(TimeLimit);
        try
        {
            // On its own thread: opening a file on a sleeping share blocks before the first await.
            return await Task.Run(() => ReadAsync(metadataId, limit.Token), limit.Token)
                .WaitAsync(limit.Token);
        }
        catch (Exception exception)
        {
            // Each storage driver has its own errors; without the facts the file plays as before.
            logger.LogDebug(
                exception,
                "The file of metadata {MetadataId} could not be probed for its offer",
                metadataId
            );
            return null;
        }
        finally
        {
            _running.TryRemove(metadataId, out _);
        }
    }

    private async Task<ProbedFacts?> ReadAsync(Ulid metadataId, CancellationToken ct)
    {
        if (await store.FindAsync(metadataId, ct) is not { } file)
            return null;

        ProbedFacts? facts = await probe.ProbeAsync(file, ct);
        if (facts is not null)
            await store.SaveAsync(file, facts, ct);
        return facts;
    }
}
