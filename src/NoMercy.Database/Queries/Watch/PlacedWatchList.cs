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
using NoMercy.Database.Queries.Progress;

namespace NoMercy.Database.Queries.Watch;

/// <summary>A playlist read from its placed files; a title kind names its files and reads its items.</summary>
internal abstract class PlacedWatchList(IDbContextFactory<MediaContext> contextFactory) : IWatchList
{
    protected abstract IQueryable<PlacedFile> Files(MediaContext context);

    protected abstract Task<List<WatchEntry>> Read(
        MediaContext context,
        List<PlacedItem> page,
        int offset,
        List<Ulid> fileIds,
        CancellationToken ct
    );

    // Whether the user may see the title at all.
    protected virtual Task<bool> Shows(MediaContext context, CancellationToken ct) =>
        Task.FromResult(true);

    protected virtual int? Answer(int items) => items;

    public async Task<int?> Count(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        if (!await Shows(context, ct))
            return null;

        return Answer(await Files(context).Items().CountAsync(ct));
    }

    public async Task<int?> PlaceOf(int itemId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        PlacedItem? at = await Files(context)
            .Items()
            .WithId(itemId)
            .InPlayOrder()
            .FirstOrDefaultAsync(ct);
        if (at is null)
            return null;

        return await Files(context).Items().Before(at).CountAsync(ct);
    }

    public async Task<int?> Named(int season, int episode, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        if (!await Shows(context, ct))
            return null;

        return await NamedId(context, season, episode, ct);
    }

    // A title without seasons names no item.
    protected virtual Task<int?> NamedId(
        MediaContext context,
        int season,
        int episode,
        CancellationToken ct
    ) => Task.FromResult<int?>(null);

    public async Task<List<WatchEntry>> Slice(int offset, int count, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<PlacedItem> page = await Files(context)
            .Items()
            .InPlayOrder()
            .Skip(offset)
            .Take(count)
            .ToListAsync(ct);
        List<Ulid> fileIds = await Files(context)
            .FileIds([.. page.Select(item => item.ItemId)])
            .ToListAsync(ct);

        return await Read(context, page, offset, fileIds, ct);
    }
}
