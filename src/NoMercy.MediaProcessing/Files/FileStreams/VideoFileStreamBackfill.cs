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
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Queries.VideoFiles;
using NoMercy.NmSystem.Lifecycle;
using Serilog.Events;
using Logger = NoMercy.NmSystem.SystemCalls.Logger;

namespace NoMercy.MediaProcessing.Files.FileStreams;

/// <summary>
/// Stores the stream rows of every video file that has none, from the JSON the
/// database already holds. Each file is one transaction, so a stop leaves no half.
/// </summary>
public sealed class VideoFileStreamBackfill(IDbContextFactory<MediaContext> contextFactory)
{
    /// <returns>How many video files got stream rows.</returns>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        int filled = 0;
        foreach (Ulid fileId in await FilesWithoutRowsAsync(ct))
        {
            await BackgroundWork.WaitWhilePausedAsync(ct);
            try
            {
                if (await FillAsync(fileId, ct))
                    filled++;
            }
            catch (JsonException exception)
            {
                Logger.App(
                    $"[StreamBackfill] video file {fileId} holds JSON that does not parse: {exception.Message}",
                    LogEventLevel.Warning
                );
            }
        }

        return filled;
    }

    private async Task<List<Ulid>> FilesWithoutRowsAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await VideoFileBackfillQueries.ListWithoutStreamsAsync(context, ct);
    }

    private async Task<bool> FillAsync(Ulid fileId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await VideoFileBackfillQueries.BackfillStreamsAsync(context, fileId, ct);
    }
}
