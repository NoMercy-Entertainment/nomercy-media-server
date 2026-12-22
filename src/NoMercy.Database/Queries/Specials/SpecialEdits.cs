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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Specials;

/// <summary>One title of a special as the edit form sends it.</summary>
public record SpecialItemReplacement(string MediaType, int MediaId, int Order);

/// <summary>The new place of one special in the list.</summary>
public record SpecialOrder(Ulid Id, int Order);

/// <summary>
/// The special writes. They only change rows: the change events and the color palette of new pictures
/// are added by the SpecialChanges service around them.
/// </summary>
public sealed class SpecialEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<bool> AddToWatchListAsync(
        Ulid specialId,
        Guid userId,
        bool add = true,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        if (!await context.Specials.AnyAsync(special => special.Id == specialId, ct))
            return false;

        IQueryable<WatchListItem> entry = context.WatchListItems.Where(w =>
            w.UserId == userId && w.SpecialId == specialId
        );

        if (!add)
        {
            await entry.ExecuteDeleteAsync(ct);
            return true;
        }

        if (await FirstPlayableFileAsync(context, specialId, ct) is null)
            return false;

        if (!await entry.AnyAsync(ct))
        {
            context.WatchListItems.Add(new() { UserId = userId, SpecialId = specialId });
            await context.SaveChangesAsync(ct);
        }

        return true;
    }

    // The first item by Order may never have been imported; only an item
    // with a file on disk can carry the entry.
    private static async Task<VideoFile?> FirstPlayableFileAsync(
        MediaContext context,
        Ulid specialId,
        CancellationToken ct
    )
    {
        SpecialItem? firstPlayableItem = await context
            .SpecialItems.Where(si => si.SpecialId == specialId)
            .Where(si =>
                (si.Movie != null && si.Movie.VideoFiles.Any(vf => vf.Folder != null))
                || (si.Episode != null && si.Episode.VideoFiles.Any(vf => vf.Folder != null))
            )
            .Include(si => si.Episode)
                .ThenInclude(e => e!.VideoFiles)
            .Include(si => si.Movie)
                .ThenInclude(m => m!.VideoFiles)
            .OrderBy(si => si.Order)
            .FirstOrDefaultAsync(ct);

        return firstPlayableItem?.Movie?.VideoFiles.Newest(vf => vf.Folder != null)
            ?? firstPlayableItem?.Episode?.VideoFiles.Newest(vf => vf.Folder != null);
    }

    public async Task<Special?> LikeSpecialAsync(
        Ulid id,
        Guid userId,
        bool like,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Special? special = await context
            .Specials.AsNoTracking()
            .FirstOrDefaultAsync(special => special.Id == id, ct);

        if (special is null)
            return null;

        if (like)
        {
            await context
                .SpecialUser.Upsert(new(special.Id, userId))
                .On(specialUser => new { specialUser.SpecialId, specialUser.UserId })
                .WhenMatched(specialUser =>
                    new() { SpecialId = specialUser.SpecialId, UserId = specialUser.UserId }
                )
                .RunAsync(ct);
            return special;
        }

        await context
            .SpecialUser.Where(specialUser =>
                specialUser.SpecialId == special.Id && specialUser.UserId == userId
            )
            .ExecuteDeleteAsync(ct);

        return special;
    }

    public async Task<Special> CreateSpecialAsync(Guid userId, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        int count = await context.Specials.CountAsync(ct);

        Special special = new() { Id = Ulid.NewUlid(), Title = $"special {count}" };

        await context
            .Specials.Upsert(special)
            .On(s => new { s.Id })
            .WhenMatched((existing, incoming) => new() { Id = incoming.Id, Title = incoming.Title })
            .RunAsync(ct);

        await context
            .SpecialUser.Upsert(new() { SpecialId = special.Id, UserId = userId })
            .On(su => new { su.SpecialId, su.UserId })
            .WhenMatched(
                (existing, incoming) =>
                    new() { SpecialId = incoming.SpecialId, UserId = incoming.UserId }
            )
            .RunAsync(ct);

        return special;
    }

    /// <summary>The special as it was before the change, so a caller can tell a changed picture.</summary>
    public async Task<Special?> GetForUpdateAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context.Specials.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
    }

    public async Task<Special?> UpdateSpecialAsync(
        Ulid id,
        string? title,
        string? overview,
        string? poster,
        string? backdrop,
        string? logo,
        string? colorPalette,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Special? special = await context.Specials.Where(s => s.Id == id).FirstOrDefaultAsync(ct);

        if (special is null)
            return null;

        if (colorPalette is not null)
            special._colorPalette = colorPalette;

        if (title is not null)
            special.Title = title;

        if (overview is not null)
            special.Overview = overview;

        if (poster is not null)
            special.Poster = poster;

        if (backdrop is not null)
            special.Backdrop = backdrop;

        if (logo is not null)
            special.Logo = logo;

        await context.SaveChangesAsync(ct);

        return special;
    }

    public async Task<Special?> DeleteSpecialAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Special? special = await context.Specials.FindAsync([id], ct);

        if (special is null)
            return null;

        context.Specials.Remove(special);
        await context.SaveChangesAsync(ct);

        return special;
    }

    public async Task ReorderSpecialsAsync(
        List<SpecialOrder> orders,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<Special> specials = await context.Specials.ToListAsync(ct);

        foreach (SpecialOrder order in orders)
        {
            Special? special = specials.FirstOrDefault(s => s.Id == order.Id);
            if (special is null)
                continue;

            special.Order = order.Order;
        }

        await context.SaveChangesAsync(ct);
    }

    public async Task<bool> ReplaceSpecialItemsAsync(
        Ulid id,
        List<SpecialItemReplacement> items,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        bool exists = await context.Specials.AnyAsync(s => s.Id == id, ct);

        if (!exists)
            return false;

        List<SpecialItem> existing = await context
            .SpecialItems.Where(si => si.SpecialId == id)
            .ToListAsync(ct);

        List<SpecialItem> unmatched = [.. existing];

        foreach (SpecialItem wanted in items.Select(item => ItemOf(id, item)))
        {
            SpecialItem? kept = unmatched.Find(row => IsSameMedia(row, wanted));

            if (kept is null)
            {
                context.SpecialItems.Add(wanted);
                continue;
            }

            kept.Order = wanted.Order;
            unmatched.Remove(kept);
        }

        context.SpecialItems.RemoveRange(unmatched);
        await context.SaveChangesAsync(ct);

        return true;
    }

    private static bool IsSameMedia(SpecialItem row, SpecialItem wanted) =>
        row.MovieId == wanted.MovieId && row.EpisodeId == wanted.EpisodeId;

    private static SpecialItem ItemOf(Ulid specialId, SpecialItemReplacement item) =>
        new()
        {
            SpecialId = specialId,
            Order = item.Order,
            MovieId = item.MediaType switch
            {
                "movie" => item.MediaId,
                _ => null,
            },
            EpisodeId = item.MediaType switch
            {
                "episode" => item.MediaId,
                _ => null,
            },
        };
}
