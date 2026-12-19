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

/// <summary>
/// Reads of a user's own video playlists. Every read checks that the playlist
/// belongs to the caller. No table is shared with the music playlists.
/// </summary>
public sealed class UserPlaylistQueries(IDbContextFactory<MediaContext> contextFactory)
{
    private const string Poster = "poster";
    private const string Logo = "logo";

    public async Task<List<UserPlaylistSummary>> GetUserPlaylistsAsync(
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<UserPlaylist> playlists = await context
            .UserPlaylists.AsNoTracking()
            .Where(p => p.UserId == userId)
            .ToListAsync(ct);

        if (playlists.Count == 0)
            return [];

        // A second, flat query: UserPlaylist carries no PlaylistItems navigation.
        List<Guid> playlistIds = [.. playlists.Select(p => p.Id)];
        Dictionary<Guid, int> itemCounts = await context
            .PlaylistItems.AsNoTracking()
            .Where(pi => playlistIds.Contains(pi.UserPlaylistId))
            .GroupBy(pi => pi.UserPlaylistId)
            .Select(g => new { UserPlaylistId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserPlaylistId, x => x.Count, ct);

        return
        [
            .. playlists.Select(p => new UserPlaylistSummary(
                p.Id,
                p.Name,
                p.Cover,
                itemCounts.GetValueOrDefault(p.Id, 0)
            )),
        ];
    }

    /// <summary>The items in order; null when the caller does not own the playlist.</summary>
    public async Task<List<PlaylistItem>?> GetPlaylistItemsAsync(
        Guid playlistId,
        Guid userId,
        string language,
        string country,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (!await Owns(context, playlistId, userId, ct))
            return null;

        // Rooted at PlaylistItem: none of the four media types point back at it.
        IQueryable<PlaylistItem> items = context
            .PlaylistItems.AsNoTracking()
            .AsSplitQuery()
            .Where(pi => pi.UserPlaylistId == playlistId);

        return await WithSpecial(
                WithEpisode(WithTv(WithMovie(items, language, country), language), language)
            )
            .OrderBy(pi => pi.Order)
            .ThenBy(pi => pi.Id)
            .ToListAsync(ct);
    }

    public async Task<bool> OwnsPlaylistAsync(
        Guid playlistId,
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Owns(context, playlistId, userId, ct);
    }

    public async Task<UserPlaylistDetail?> GetPlaylistAsync(
        Guid playlistId,
        Guid userId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        UserPlaylist? playlist = await context
            .UserPlaylists.AsNoTracking()
            .Where(p => p.Id == playlistId && p.UserId == userId)
            .FirstOrDefaultAsync(ct);

        return playlist switch
        {
            null => null,
            _ => new UserPlaylistDetail(
                playlist.Id,
                playlist.Name,
                playlist.Description,
                playlist.Cover
            ),
        };
    }

    /// <summary>True if the playlist exists and the user owns it.</summary>
    internal static Task<bool> Owns(
        MediaContext context,
        Guid playlistId,
        Guid userId,
        CancellationToken ct
    ) => context.UserPlaylists.AnyAsync(p => p.Id == playlistId && p.UserId == userId, ct);

    private static IQueryable<PlaylistItem> WithMovie(
        IQueryable<PlaylistItem> items,
        string language,
        string country
    ) =>
        items
            .Include(pi => pi.Movie)
                .ThenInclude(m => m!.Images.Where(i => i.Type == Poster || i.Type == Logo))
            .Include(pi => pi.Movie)
                .ThenInclude(m => m!.Translations.Where(t => t.Iso6391 == language))
            .Include(pi => pi.Movie)
                .ThenInclude(m => m!.VideoFiles.Where(v => v.Folder != null))
            .Include(pi => pi.Movie)
                .ThenInclude(m =>
                    m!
                        .CertificationMovies.Where(c =>
                            c.Certification.Iso31661 == "US" || c.Certification.Iso31661 == country
                        )
                        .OrderBy(c => c.CertificationId)
                        .Take(1)
                )
                    .ThenInclude(c => c.Certification);

    private static IQueryable<PlaylistItem> WithTv(
        IQueryable<PlaylistItem> items,
        string language
    ) =>
        items
            .Include(pi => pi.Tv)
                .ThenInclude(tv => tv!.Images.Where(i => i.Type == Poster || i.Type == Logo))
            .Include(pi => pi.Tv)
                .ThenInclude(tv => tv!.Translations.Where(t => t.Iso6391 == language));

    private static IQueryable<PlaylistItem> WithEpisode(
        IQueryable<PlaylistItem> items,
        string language
    ) =>
        items
            .Include(pi => pi.Episode)
                .ThenInclude(e => e!.Tv)
            .Include(pi => pi.Episode)
                .ThenInclude(e => e!.Images.Where(i => i.Type == "still"))
            .Include(pi => pi.Episode)
                .ThenInclude(e => e!.Translations.Where(t => t.Iso6391 == language))
            .Include(pi => pi.Episode)
                .ThenInclude(e => e!.VideoFiles.Where(v => v.Folder != null));

    private static IQueryable<PlaylistItem> WithSpecial(IQueryable<PlaylistItem> items) =>
        items.Include(pi => pi.Special);
}
