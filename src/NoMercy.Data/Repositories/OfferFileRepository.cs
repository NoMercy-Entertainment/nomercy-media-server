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
using NoMercy.Database;
using NoMercy.Database.Models.Media;

namespace NoMercy.Data.Repositories;

public class OfferFileRepository(IDbContextFactory<MediaContext> contextFactory)
    : IOfferFileRepository
{
    public async Task<List<VideoFile>> ListItemFilesAsync(
        IReadOnlyCollection<Ulid> ids,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        var items = await context
            .VideoFiles.AsNoTracking()
            .Where(file => ids.Contains(file.Id))
            .Select(file => new { file.MovieId, file.EpisodeId })
            .ToListAsync(ct);
        int?[] movieIds = [.. items.Select(item => item.MovieId).Where(id => id is not null)];
        int?[] episodeIds = [.. items.Select(item => item.EpisodeId).Where(id => id is not null)];

        return await context
            .VideoFiles.AsNoTracking()
            .Include(file => file.Metadata)
            .Where(file =>
                ids.Contains(file.Id)
                || (
                    file.Folder != null
                    && (movieIds.Contains(file.MovieId) || episodeIds.Contains(file.EpisodeId))
                )
            )
            .OrderByDescending(file => file.Id)
            .ToListAsync(ct);
    }
}
