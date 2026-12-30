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
/// Once per install, queues a <see cref="MusicCoverRepairJob"/> that re-fetches
/// the art for covers whose file was never stored. Not repeated on every boot:
/// an artist FanArt has nothing for would be asked about again each time.
/// </summary>
public class MusicCoverRepairStartupService(ILogger<MusicCoverRepairStartupService> logger)
    : IHostedService
{
    private const string DoneKey = "music_cover_repair_done";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await MusicRepairDispatch.OnceAsync(
                DoneKey,
                runner => runner.Dispatcher.Dispatch(new MusicCoverRepairJob()),
                () => logger.LogInformation("Music cover repair job dispatched on startup"),
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to dispatch music cover repair on startup; continuing");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
