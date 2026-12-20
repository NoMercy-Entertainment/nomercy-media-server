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
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Data.Services;

/// <summary>Music genre cards with their covers: the genre query plus the cover pick, which needs the artwork store.</summary>
/// <param name="coverIsStored">Whether a cover file is in the artwork store; production passes <see cref="MusicCoverPresence.IsStoredAsync"/>.</param>
public sealed class MusicGenreCards(
    MusicGenreQueries genreQueries,
    IDbContextFactory<MediaContext> contextFactory,
    Func<string, Task<bool>> coverIsStored
)
{
    public async Task<List<MusicGenreCardDto>> GetMusicGenreCardsAsync(
        Guid userId,
        CancellationToken ct = default
    )
    {
        List<MusicGenreCardRow> rows = await genreQueries.GetMusicGenreCardRowsAsync(userId, ct);
        return await FillAsync(userId, rows, ct);
    }

    public async Task<List<MusicGenreCardDto>> GetPaginatedMusicGenreCardsAsync(
        Guid userId,
        string letter,
        int take,
        int page,
        CancellationToken ct = default
    )
    {
        List<MusicGenreCardRow> rows = await genreQueries.GetPaginatedMusicGenreCardRowsAsync(
            userId,
            letter,
            take,
            page,
            ct
        );
        return await FillAsync(userId, rows, ct);
    }

    public async Task<GroupPoster[]> GetMusicGenreCoversAsync(
        Guid userId,
        Guid genreId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Dictionary<Guid, GroupPoster[]> covers = await MusicGroupCovers.ForGenresAsync(
            context,
            userId,
            [genreId],
            coverIsStored,
            ct
        );
        return covers.GetValueOrDefault(genreId) ?? [];
    }

    private async Task<List<MusicGenreCardDto>> FillAsync(
        Guid userId,
        List<MusicGenreCardRow> rows,
        CancellationToken ct
    )
    {
        List<MusicGenreCardDto> genres =
        [
            .. rows.Select(row => new MusicGenreCardDto
            {
                Id = row.Id,
                Name = row.Name,
                TrackCount = row.TrackCount,
            }),
        ];
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await MusicGroupCovers.FillGenresAsync(context, userId, genres, coverIsStored, ct);
    }
}
