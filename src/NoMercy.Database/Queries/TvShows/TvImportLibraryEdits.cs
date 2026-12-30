// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

public static class TvImportLibraryEdits
{
    public static async Task LinkToLibrary(
        MediaContext context,
        Library library,
        Tv tv,
        string? addedBy = null
    )
    {
        // A show belongs to exactly one library - Tv.LibraryId is a single FK,
        // so the join table must agree. Drop any link to a library other than
        // the one being linked here before upserting, otherwise re-importing a
        // show under a different library accumulates a second, stale row
        // instead of moving the link.
        await context
            .LibraryTv.Where(lt => lt.TvId == tv.Id && lt.LibraryId != library.Id)
            .ExecuteDeleteAsync();

        await context
            .LibraryTv.Upsert(new(library.Id, tv.Id, addedBy))
            .On(v => new { v.LibraryId, v.TvId })
            // A link that already exists keeps the origin it was created with. A
            // scan re-running over a show the owner added must not quietly
            // downgrade it to something a file brought in.
            .WhenMatched(
                (stored, incoming) => new() { LibraryId = incoming.LibraryId, TvId = incoming.TvId }
            )
            .RunAsync();
    }

    public static Task<Library?> GetLibraryByTypeAsync(MediaContext context, string type)
    {
        return context.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Type == type);
    }

    public static Task<Library?> GetLibraryByIdAsync(MediaContext context, Ulid id)
    {
        return context.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id);
    }

    public static Task<Ulid?> GetCurrentLibraryIdAsync(MediaContext context, int tvId)
    {
        return context
            .Tvs.AsNoTracking()
            .Where(t => t.Id == tvId)
            .Select(t => (Ulid?)t.LibraryId)
            .FirstOrDefaultAsync();
    }

    public static async Task<bool> EnsureFiledUnderLibraryTypeAsync(
        MediaContext context,
        int tvId,
        string libraryType
    )
    {
        Library? target = await context
            .Libraries.AsNoTracking()
            .FirstOrDefaultAsync(library => library.Type == libraryType);
        if (target is null)
            return false;

        // The read and both writes share one transaction, and the writes are
        // set-based: nothing is left tracked on the import's shared context,
        // and a scan linking the show at the same moment cannot make the move
        // fail (the delete removes whatever is there, the upsert absorbs a
        // link that already exists). A transaction the caller already opened
        // stays the caller's to commit.
        if (context.Database.CurrentTransaction is not null)
            return await RefileAsync(context, tvId, target.Id);

        await using IDbContextTransaction transaction =
            await context.Database.BeginTransactionAsync();
        bool changed = await RefileAsync(context, tvId, target.Id);
        await transaction.CommitAsync();
        return changed;
    }

    private static async Task<bool> RefileAsync(
        MediaContext context,
        int tvId,
        Ulid targetLibraryId
    )
    {
        Ulid? currentLibraryId = await GetCurrentLibraryIdAsync(context, tvId);
        if (currentLibraryId is null)
            return false;

        List<LibraryTv> links = await context
            .LibraryTv.AsNoTracking()
            .Where(link => link.TvId == tvId)
            .ToListAsync();
        bool linksAgree = links.All(link => link.LibraryId == targetLibraryId);
        if (currentLibraryId == targetLibraryId && linksAgree)
            return false;

        if (currentLibraryId != targetLibraryId)
            await context
                .Tvs.Where(tv => tv.Id == tvId)
                .ExecuteUpdateAsync(set => set.SetProperty(tv => tv.LibraryId, targetLibraryId));

        if (!linksAgree)
            await MoveLinksAsync(context, links, targetLibraryId, tvId);

        return true;
    }

    private static async Task MoveLinksAsync(
        MediaContext context,
        List<LibraryTv> links,
        Ulid targetLibraryId,
        int tvId
    )
    {
        string addedBy = links.Any(link => link.AddedBy == LibraryLinkOrigin.Manual) switch
        {
            true => LibraryLinkOrigin.Manual,
            false => LibraryLinkOrigin.File,
        };
        DateTime? addedAt = links.Min(link => link.AddedAt);

        await context
            .LibraryTv.Where(link => link.TvId == tvId && link.LibraryId != targetLibraryId)
            .ExecuteDeleteAsync();

        await context
            .LibraryTv.Upsert(new(targetLibraryId, tvId, addedBy) { AddedAt = addedAt })
            .On(link => new { link.LibraryId, link.TvId })
            .WhenMatched(
                (existing, incoming) =>
                    new()
                    {
                        LibraryId = incoming.LibraryId,
                        TvId = incoming.TvId,
                        AddedBy = incoming.AddedBy,
                        AddedAt = incoming.AddedAt,
                    }
            )
            .RunAsync();
    }
}
