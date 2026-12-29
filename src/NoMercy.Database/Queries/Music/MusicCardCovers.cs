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
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Music;

/// <summary>Gives the genre and playlist cards of a page the album covers today's cards show.</summary>
/// <param name="coverIsStored">Whether a cover file is in the artwork store; production passes <see cref="MusicCoverPresence.IsStoredAsync"/>.</param>
public sealed class MusicCardCovers(
    IDbContextFactory<MediaContext> contextFactory,
    Func<string, Task<bool>> coverIsStored
)
{
    public async Task<List<MusicCardRow>> FillAsync(
        Guid userId,
        List<MusicCardRow> cards,
        CancellationToken ct
    )
    {
        ILookup<MusicKind, Guid> bare = cards
            .Where(card => card.ShowsAlbums)
            .ToLookup(card => card.Kind, card => Guid.Parse(card.Id));

        if (bare.Count == 0)
            return cards;

        Dictionary<Guid, GroupPoster[]> covers = await CoversOf(userId, bare, ct);

        return
        [
            .. cards.Select(card =>
                card with
                {
                    Covers = covers.GetValueOrDefault(Guid.Parse(card.Id)) ?? [],
                }
            ),
        ];
    }

    private async Task<Dictionary<Guid, GroupPoster[]>> CoversOf(
        Guid userId,
        ILookup<MusicKind, Guid> bare,
        CancellationToken ct
    )
    {
        List<Guid> genres = [.. bare[MusicKind.Genre]];
        List<Guid> playlists = [.. bare[MusicKind.Playlist]];
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return new([
            .. await MusicGroupCovers.ForGenresAsync(context, userId, genres, coverIsStored, ct),
            .. await MusicGroupCovers.ForPlaylistsAsync(context, playlists, coverIsStored, ct),
        ]);
    }
}
