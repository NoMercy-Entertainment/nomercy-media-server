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
using NoMercy.Database.Models.Playlists;

namespace NoMercy.Database.Queries.Playlists;

/// <summary>Writes of a user's own video playlists. Every write checks that the playlist belongs to the caller.</summary>
public sealed class UserPlaylistEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<Guid> CreatePlaylistAsync(
        Guid userId,
        string name,
        string? description = null,
        string? cover = null,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        UserPlaylist playlist = new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            Cover = cover,
            UserId = userId,
        };

        context.UserPlaylists.Add(playlist);
        await context.SaveChangesAsync(ct);

        return playlist.Id;
    }

    /// <summary>Appends, or inserts at <paramref name="order"/>; null when not owned or the media is missing.</summary>
    public async Task<PlaylistItem?> AddItemAsync(
        Guid playlistId,
        Guid userId,
        PlaylistItemRef item,
        int? order = null,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (!await UserPlaylistQueries.Owns(context, playlistId, userId, ct))
            return null;

        if (!await MediaExistsAsync(context, item, ct))
            return null;

        int targetOrder = await TargetOrderAsync(context, playlistId, order, ct);

        PlaylistItem playlistItem = new()
        {
            Id = Ulid.NewUlid(),
            UserPlaylistId = playlistId,
            Kind = item.Kind,
            Order = targetOrder,
            MovieId = item.MovieId,
            TvId = item.TvId,
            EpisodeId = item.EpisodeId,
            SpecialId = item.SpecialId,
        };

        context.PlaylistItems.Add(playlistItem);
        await context.SaveChangesAsync(ct);

        return playlistItem;
    }

    public async Task<bool> RemoveItemAsync(
        Guid playlistId,
        Guid userId,
        Ulid itemId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        PlaylistItem? item = await context
            .PlaylistItems.Where(pi =>
                pi.Id == itemId
                && pi.UserPlaylistId == playlistId
                && pi.UserPlaylist.UserId == userId
            )
            .FirstOrDefaultAsync(ct);

        if (item is null)
            return false;

        context.PlaylistItems.Remove(item);
        await context.SaveChangesAsync(ct);

        return true;
    }

    /// <summary>Rejects unless the caller owns the playlist and the ids are exactly its current items.</summary>
    public async Task<bool> ReorderAsync(
        Guid playlistId,
        Guid userId,
        IReadOnlyList<Ulid> orderedItemIds,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (!await UserPlaylistQueries.Owns(context, playlistId, userId, ct))
            return false;

        List<PlaylistItem> items = await context
            .PlaylistItems.Where(pi => pi.UserPlaylistId == playlistId)
            .ToListAsync(ct);

        // A partial or stale list is rejected, never a silent reorder of a subset.
        HashSet<Ulid> currentIds = [.. items.Select(i => i.Id)];
        HashSet<Ulid> requestedIds = [.. orderedItemIds];
        if (currentIds.Count != requestedIds.Count || !currentIds.SetEquals(requestedIds))
            return false;

        Dictionary<Ulid, PlaylistItem> byId = items.ToDictionary(i => i.Id);
        for (int index = 0; index < orderedItemIds.Count; index++)
            byId[orderedItemIds[index]].Order = index;

        await context.SaveChangesAsync(ct);

        return true;
    }

    /// <summary>Two items trade places; false when the list is not the caller's or misses one of them.</summary>
    public async Task<bool> SwapItemsAsync(
        Guid playlistId,
        Guid userId,
        Ulid first,
        Ulid second,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<PlaylistItem> items = await context
            .PlaylistItems.Where(item =>
                item.UserPlaylistId == playlistId && item.UserPlaylist.UserId == userId
            )
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Id)
            .ToListAsync(ct);
        int firstPlace = items.FindIndex(item => item.Id == first);
        int secondPlace = items.FindIndex(item => item.Id == second);
        if (firstPlace < 0 || secondPlace < 0)
            return false;

        (items[firstPlace], items[secondPlace]) = (items[secondPlace], items[firstPlace]);

        // Every place is written again: old lists can hold the same order number twice.
        for (int place = 0; place < items.Count; place++)
            items[place].Order = place;
        await context.SaveChangesAsync(ct);

        return true;
    }

    /// <summary>Applies only the non-null arguments; false when the caller does not own the playlist.</summary>
    public async Task<bool> UpdatePlaylistAsync(
        Guid playlistId,
        Guid userId,
        string? name,
        string? description,
        string? cover,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        UserPlaylist? playlist = await context
            .UserPlaylists.Where(p => p.Id == playlistId && p.UserId == userId)
            .FirstOrDefaultAsync(ct);

        if (playlist is null)
            return false;

        if (name is not null)
            playlist.Name = name;
        if (description is not null)
            playlist.Description = description;
        if (cover is not null)
            playlist.Cover = cover;

        await context.SaveChangesAsync(ct);

        return true;
    }

    public async Task<bool> DeletePlaylistAsync(
        Guid playlistId,
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        // The items cascade-delete through FK_PlaylistItems_UserPlaylists_UserPlaylistId.
        int deleted = await context
            .UserPlaylists.Where(p => p.Id == playlistId && p.UserId == userId)
            .ExecuteDeleteAsync(ct);

        return deleted > 0;
    }

    private static async Task<int> TargetOrderAsync(
        MediaContext context,
        Guid playlistId,
        int? order,
        CancellationToken ct
    )
    {
        if (!order.HasValue)
        {
            int? maxOrder = await context
                .PlaylistItems.Where(pi => pi.UserPlaylistId == playlistId)
                .Select(pi => (int?)pi.Order)
                .MaxAsync(ct);
            return (maxOrder ?? -1) + 1;
        }

        int targetOrder = order.Value;
        // Make room: every item at or past the target shifts down by one.
        await context
            .PlaylistItems.Where(pi => pi.UserPlaylistId == playlistId && pi.Order >= targetOrder)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(pi => pi.Order, pi => pi.Order + 1),
                ct
            );
        return targetOrder;
    }

    private static Task<bool> MediaExistsAsync(
        MediaContext context,
        PlaylistItemRef item,
        CancellationToken ct
    ) =>
        item.Kind switch
        {
            PlaylistItemKind.Movie => context.Movies.AnyAsync(m => m.Id == item.MovieId, ct),
            PlaylistItemKind.Tv => context.Tvs.AnyAsync(t => t.Id == item.TvId, ct),
            PlaylistItemKind.Episode => context.Episodes.AnyAsync(e => e.Id == item.EpisodeId, ct),
            PlaylistItemKind.Special => context.Specials.AnyAsync(s => s.Id == item.SpecialId, ct),
            _ => Task.FromResult(false),
        };
}
