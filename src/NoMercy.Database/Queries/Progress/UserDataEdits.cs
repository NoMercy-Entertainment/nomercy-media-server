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

using FlexLabs.EntityFrameworkCore.Upsert;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Progress;

/// <summary>Writes of one user's resume points and playback preferences.</summary>
public sealed class UserDataEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<int> DeleteUserDataAsync(
        List<UserData> userData,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        context.UserData.RemoveRange(userData);
        return await context.SaveChangesAsync(ct);
    }

    public async Task<int> RemoveForItemAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    )
    {
        // Guard: a null id must not fall through to `Column == null`, which would
        // match every row whose other id columns are null: a mass-delete.
        if (!UserDataQueries.HasItemId(type, intId, ulidId))
            return 0;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<UserData>? query = UserDataQueries.ForItem(context, userId, type, intId, ulidId);
        if (query is null)
            return 0;

        // Hidden, not deleted: "Watched" must keep the resume point of every episode.
        return await query.ExecuteUpdateAsync(
            setters => setters.SetProperty(data => data.RemovedFromContinueWatching, true),
            ct
        );
    }

    public async Task<int> HideFromContinueWatchingAsync(
        IEnumerable<UserData> userData,
        CancellationToken ct = default
    )
    {
        List<Ulid> ids = [.. userData.Select(data => data.Id)];
        if (ids.Count == 0)
            return 0;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .UserData.Where(data => ids.Contains(data.Id))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(data => data.RemovedFromContinueWatching, true),
                ct
            );
    }

    public async Task<int> RemoveWatchListCardAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    )
    {
        if (!UserDataQueries.HasItemId(type, intId, ulidId))
            return 0;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<UserData>? progress = UserDataQueries.ForItem(
            context,
            userId,
            type,
            intId,
            ulidId
        );
        if (progress is null || await progress.AnyAsync(ct))
            return 0;

        IQueryable<WatchListItem> items = context.WatchListItems.Where(w => w.UserId == userId);
        items = type switch
        {
            MediaTypes.MovieMediaType => items.Where(w => w.MovieId == intId),
            MediaTypes.TvMediaType => items.Where(w => w.TvId == intId),
            MediaTypes.SpecialMediaType => items.Where(w => w.SpecialId == ulidId),
            _ => items.Where(w => w.CollectionId == intId),
        };
        return await items.ExecuteDeleteAsync(ct);
    }

    public async Task<bool> UpsertWatchProgressAsync(
        WatchProgress progress,
        CancellationToken ct = default
    )
    {
        ProgressTarget? target = ResolveTarget(progress);
        if (target is null)
            return false;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        if (!await TargetExistsAsync(context, progress.VideoFileId, target, ct))
            return false;

        FinishedPlayFile? file = await context
            .VideoFiles.Where(videoFile => videoFile.Id == progress.VideoFileId)
            .Select(videoFile => new FinishedPlayFile(videoFile.Duration, videoFile.EpisodeId))
            .FirstOrDefaultAsync(ct);
        int? storedTime = await StoredTimeAsync(context, progress, target, ct);

        await RunUpsertAsync(context, progress, target, ct);
        await RecordFinishAsync(context, progress, (target, file, storedTime), ct);
        return true;
    }

    public async Task SavePlaybackPreferenceAsync(
        PlaybackPreference preference,
        string playlistType
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        UpsertCommandBuilder<PlaybackPreference> query = context.PlaybackPreferences.Upsert(
            preference
        );

        OnPreferenceKey(query, playlistType);

        await query
            .WhenMatched(
                (_, incoming) =>
                    new()
                    {
                        _audio = incoming._audio,
                        _video = incoming._video,
                        _subtitle = incoming._subtitle,
                    }
            )
            .RunAsync();
    }

    public async Task SaveLibraryPreferenceIfMissingAsync(
        PlaybackPreference preference,
        string? libraryType
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        bool hasLibraryPreference = await context.PlaybackPreferences.AnyAsync(p =>
            p.UserId == preference.UserId && p.Library != null && p.Library.Type == libraryType
        );
        if (hasLibraryPreference)
            return;

        preference.LibraryId = await context
            .Libraries.Where(library => library.Type == libraryType)
            .Select(library => library.Id)
            .FirstOrDefaultAsync();

        await context
            .PlaybackPreferences.Upsert(preference)
            .On(p => new { p.UserId, p.LibraryId })
            .WhenMatched(
                (_, incoming) =>
                    new()
                    {
                        LibraryId = incoming.LibraryId,
                        _audio = incoming._audio,
                        _video = incoming._video,
                        _subtitle = incoming._subtitle,
                    }
            )
            .RunAsync();
    }

    private static void OnPreferenceKey(
        UpsertCommandBuilder<PlaybackPreference> query,
        string playlistType
    )
    {
        switch (playlistType)
        {
            case MediaTypes.MovieMediaType:
                query.On(p => new { p.UserId, p.MovieId });
                break;
            case MediaTypes.TvMediaType:
            case MediaTypes.AnimeMediaType:
                query.On(p => new { p.UserId, p.TvId });
                break;
            case MediaTypes.CollectionMediaType:
                query.On(p => new { p.UserId, p.CollectionId });
                break;
            case MediaTypes.SpecialMediaType:
                query.On(p => new { p.UserId, p.SpecialId });
                break;
        }
    }

    /// <summary>The title a progress report points at; at most one of the four ids is not what the type implies.</summary>
    private sealed record ProgressTarget(
        int? MovieId,
        int? TvId,
        int? CollectionId,
        Ulid? SpecialId
    );

    private sealed record FinishedPlayFile(string? Duration, int? EpisodeId);

    private static ProgressTarget? ResolveTarget(WatchProgress progress)
    {
        int? movieId = progress.PlaylistType switch
        {
            MediaTypes.MovieMediaType => progress.TmdbId,
            _ => null,
        };
        int? tvId = progress.PlaylistType switch
        {
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType => progress.TmdbId,
            _ => null,
        };

        return progress.PlaylistType switch
        {
            MediaTypes.MovieMediaType or MediaTypes.TvMediaType or MediaTypes.AnimeMediaType => new(
                movieId,
                tvId,
                null,
                null
            ),
            MediaTypes.CollectionMediaType
                when int.TryParse(progress.PlaylistId, out int parsedCollection) => new(
                movieId,
                tvId,
                parsedCollection,
                null
            ),
            MediaTypes.SpecialMediaType
                when Ulid.TryParse(progress.PlaylistId, out Ulid parsedSpecial) => new(
                movieId,
                tvId,
                null,
                parsedSpecial
            ),
            _ => null,
        };
    }

    private static async Task<bool> TargetExistsAsync(
        MediaContext context,
        Ulid videoFileId,
        ProgressTarget target,
        CancellationToken ct
    )
    {
        (int? movieId, int? tvId, int? collectionId, Ulid? specialId) = target;
        if (!await context.VideoFiles.AnyAsync(file => file.Id == videoFileId, ct))
            return false;
        if (movieId is not null && !await context.Movies.AnyAsync(m => m.Id == movieId, ct))
            return false;
        if (tvId is not null && !await context.Tvs.AnyAsync(t => t.Id == tvId, ct))
            return false;
        if (
            collectionId is not null
            && !await context.Collections.AnyAsync(c => c.Id == collectionId, ct)
        )
            return false;
        return specialId is null || await context.Specials.AnyAsync(s => s.Id == specialId, ct);
    }

    private static async Task<int?> StoredTimeAsync(
        MediaContext context,
        WatchProgress progress,
        ProgressTarget target,
        CancellationToken ct
    )
    {
        (int? movieId, int? tvId, int? collectionId, Ulid? specialId) = target;
        return await context
            .UserData.Where(data =>
                data.UserId == progress.UserId
                && data.VideoFileId == progress.VideoFileId
                && data.MovieId == movieId
                && data.TvId == tvId
                && data.CollectionId == collectionId
                && data.SpecialId == specialId
            )
            .Select(data => data.Time)
            .FirstOrDefaultAsync(ct);
    }

    private static UserData NewRow(WatchProgress progress, ProgressTarget target) =>
        new()
        {
            UserId = progress.UserId,
            Type = progress.PlaylistType,
            Time = progress.Time,
            VideoFileId = progress.VideoFileId,
            Audio = progress.Audio,
            Subtitle = progress.Subtitle,
            SubtitleType = progress.SubtitleType,
            MovieId = target.MovieId,
            TvId = target.TvId,
            CollectionId = target.CollectionId,
            SpecialId = target.SpecialId,
        };

    private static UpsertCommandBuilder<UserData> OnItemKey(
        UpsertCommandBuilder<UserData> query,
        string playlistType
    ) =>
        playlistType switch
        {
            MediaTypes.MovieMediaType => query.On(x => new
            {
                x.VideoFileId,
                x.UserId,
                x.MovieId,
            }),
            MediaTypes.CollectionMediaType => query.On(x => new
            {
                x.VideoFileId,
                x.UserId,
                x.CollectionId,
            }),
            MediaTypes.SpecialMediaType => query.On(x => new
            {
                x.VideoFileId,
                x.UserId,
                x.SpecialId,
            }),
            _ => query.On(x => new
            {
                x.VideoFileId,
                x.UserId,
                x.TvId,
            }),
        };

    private static async Task RunUpsertAsync(
        MediaContext context,
        WatchProgress progress,
        ProgressTarget target,
        CancellationToken ct
    )
    {
        UpsertCommandBuilder<UserData> query = OnItemKey(
            context.UserData.Upsert(NewRow(progress, target)),
            progress.PlaylistType
        );

        await query
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Id = stored.Id,
                        Type = incoming.Type,
                        MovieId = incoming.MovieId,
                        TvId = incoming.TvId,
                        CollectionId = incoming.CollectionId,
                        SpecialId = incoming.SpecialId,
                        Time = incoming.Time,
                        Audio = incoming.Audio,
                        Subtitle = incoming.Subtitle,
                        SubtitleType = incoming.SubtitleType,
                        LastPlayedDate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                        RemovedFromContinueWatching = false,
                    }
            )
            .RunAsync(ct);
    }

    private static async Task RecordFinishAsync(
        MediaContext context,
        WatchProgress progress,
        (ProgressTarget Target, FinishedPlayFile? File, int? StoredTime) seen,
        CancellationToken ct
    )
    {
        bool isMovie =
            progress.PlaylistType is MediaTypes.MovieMediaType or MediaTypes.CollectionMediaType;
        int durationSeconds = seen.File?.Duration?.ToSeconds() ?? 0;
        if (
            !WatchedRules.IsFinished(isMovie, progress.Time, durationSeconds)
            || WatchedRules.IsFinished(isMovie, seen.StoredTime ?? 0, durationSeconds)
        )
            return;

        context.WatchHistory.Add(
            new()
            {
                UserId = progress.UserId,
                VideoFileId = progress.VideoFileId,
                Type = progress.PlaylistType,
                MovieId = seen.Target.MovieId,
                TvId = seen.Target.TvId,
                EpisodeId = seen.File?.EpisodeId,
                CollectionId = seen.Target.CollectionId,
                SpecialId = seen.Target.SpecialId,
            }
        );
        await context.SaveChangesAsync(ct);
    }
}
