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

using NoMercy.Data.Jobs;

namespace NoMercy.Service.Workers;

/// <summary>
/// Once per install, queues a <see cref="MusicTrackArtistRepairJob"/> that gives the tracks
/// the track repair stored without artists their artists back. Not repeated on every boot:
/// a track MusicBrainz credits no artist for would be looked up again each time.
/// </summary>
public class MusicTrackArtistRepairStartupService(
    ILogger<MusicTrackArtistRepairStartupService> logger
) : IHostedService
{
    private const string DoneKey = "music_track_artist_repair_done";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await MusicRepairDispatch.OnceAsync(
                DoneKey,
                runner => runner.Dispatcher.Dispatch(new MusicTrackArtistRepairJob()),
                () => logger.LogInformation("Music track artist repair job dispatched on startup"),
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to dispatch music track artist repair on startup; continuing"
            );
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
