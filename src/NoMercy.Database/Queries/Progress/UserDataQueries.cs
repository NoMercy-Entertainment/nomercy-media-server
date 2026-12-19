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
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Progress;

/// <summary>Reads of one user's resume points and playback preferences.</summary>
public sealed class UserDataQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<UserData>> GetUserDataAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    )
    {
        return await RunAsync(
            query: query => query.ToListAsync(ct),
            none: [],
            item: (userId, type, intId, ulidId),
            ct: ct
        );
    }

    public async Task<UserData?> GetUserDataSingleAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    )
    {
        return await RunAsync(
            query: query => query.FirstOrDefaultAsync(ct),
            none: null,
            item: (userId, type, intId, ulidId),
            ct: ct
        );
    }

    private async Task<T> RunAsync<T>(
        Func<IQueryable<UserData>, Task<T>> query,
        T none,
        (Guid UserId, string Type, int? IntId, Ulid? UlidId) item,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<UserData>? rows = ForItem(
            context,
            item.UserId,
            item.Type,
            item.IntId,
            item.UlidId
        );
        return rows switch
        {
            null => none,
            _ => await query(rows),
        };
    }

    public async Task<User?> GetWithPlaybackPreferencesAsync(Guid userId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Users.Include(u => u.PlaybackPreferences)
                .ThenInclude(playbackPreference => playbackPreference.Library)
                    .ThenInclude(library => library!.LibraryTvs)
            .Include(u => u.PlaybackPreferences)
                .ThenInclude(playbackPreference => playbackPreference.Library)
                    .ThenInclude(library => library!.LibraryMovies)
            .FirstOrDefaultAsync(u => u.Id == userId);
    }

    /// <summary>One user's rows for one item; null for a type that has no such rows.</summary>
    internal static IQueryable<UserData>? ForItem(
        MediaContext context,
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId
    )
    {
        IQueryable<UserData> query = context
            .UserData.AsNoTracking()
            .Where(data => data.UserId.Equals(userId));

        return type switch
        {
            MediaTypes.MovieMediaType => query.Where(data => data.MovieId == intId),
            MediaTypes.TvMediaType => query.Where(data => data.TvId == intId),
            MediaTypes.SpecialMediaType => query.Where(data => data.SpecialId == ulidId),
            MediaTypes.CollectionMediaType => query.Where(data => data.CollectionId == intId),
            _ => null,
        };
    }

    /// <summary>True when the id that the type needs is present.</summary>
    internal static bool HasItemId(string type, int? intId, Ulid? ulidId) =>
        type switch
        {
            MediaTypes.MovieMediaType or MediaTypes.TvMediaType or MediaTypes.CollectionMediaType =>
                intId is not null,
            MediaTypes.SpecialMediaType => ulidId is not null,
            _ => false,
        };
}
