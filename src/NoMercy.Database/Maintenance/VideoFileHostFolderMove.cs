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
using Microsoft.EntityFrameworkCore.Storage;
using NoMercy.Database.Infrastructure;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Maintenance;

public static class VideoFileHostFolderMove
{
    // Scans once stored a rooted local folder without its slash. Storing the right path
    // beside such a row would replace it, and the watch progress goes with the old Id.
    public static async Task AdoptSlashlessRowAsync(
        this MediaContext context,
        VideoFile incoming,
        CancellationToken ct = default
    )
    {
        string slashless = incoming.HostFolder.TrimStart('/');
        if (slashless.Length == incoming.HostFolder.Length)
            return;

        VideoFile? older = await context
            .VideoFiles.AsNoTracking()
            .FirstOrDefaultAsync(
                file =>
                    file.Filename == incoming.Filename
                    && file.HostFolder == slashless
                    && file.Share == incoming.Share,
                ct
            );
        if (older is not null)
            await context.MoveVideoFileAsync(older.Id, incoming.HostFolder, ct);
    }

    // The row keeps its Id. When another row already holds the target path, that row gets
    // the watch progress and the old one stays for the rescan to remove.
    public static async Task MoveVideoFileAsync(
        this MediaContext context,
        Ulid fileId,
        string hostFolder,
        CancellationToken ct = default
    )
    {
        await using IDbContextTransaction? transaction = await context.BeginUnlessOpenAsync(ct);

        IQueryable<VideoFile> moving = context.VideoFiles.Where(file => file.Id == fileId);
        VideoFile? holder = await context
            .VideoFiles.AsNoTracking()
            .FirstOrDefaultAsync(
                file =>
                    file.HostFolder == hostFolder
                    && moving.Any(old => old.Filename == file.Filename),
                ct
            );

        if (holder is not null)
            await context.MoveWatchProgressAsync(fileId, holder.Id, ct);
        else
            await moving.ExecuteUpdateAsync(
                setters => setters.SetProperty(file => file.HostFolder, hostFolder),
                ct
            );

        if (transaction is not null)
            await transaction.CommitAsync(ct);
    }

    private static async Task MoveWatchProgressAsync(
        this MediaContext context,
        Ulid fromId,
        Ulid toId,
        CancellationToken ct
    )
    {
        await context
            .WatchHistory.Where(play => play.VideoFileId == fromId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(play => play.VideoFileId, toId), ct);

        List<UserData> rows = await context
            .UserData.IgnoreQueryFilters()
            .Where(data => data.VideoFileId == fromId || data.VideoFileId == toId)
            .ToListAsync(ct);

        foreach (UserData moving in rows.Where(data => data.VideoFileId == fromId).ToList())
        {
            List<UserData> rivals =
            [
                .. rows.Where(data => data.VideoFileId == toId && IsSameTitle(data, moving)),
            ];
            KeepLatestPlay(context, moving, rivals, toId);
        }

        await context.SaveChangesAsync(ct);
    }

    // One viewer has one entry per title and file, so of two the latest play wins.
    private static void KeepLatestPlay(
        MediaContext context,
        UserData moving,
        List<UserData> rivals,
        Ulid toId
    )
    {
        UserData? newer = rivals.Find(rival =>
            string.CompareOrdinal(rival.LastPlayedDate, moving.LastPlayedDate) >= 0
        );
        if (newer is not null)
        {
            newer.Rating ??= moving.Rating;
            return;
        }

        moving.Rating ??= rivals
            .Select(rival => rival.Rating)
            .FirstOrDefault(rating => rating is not null);
        context.UserData.RemoveRange(rivals);
        moving.VideoFileId = toId;
    }

    // Mirrors the four unique indexes of UserData.
    private static bool IsSameTitle(UserData left, UserData right) =>
        left.UserId == right.UserId
        && (
            (left.MovieId is not null && left.MovieId == right.MovieId)
            || (left.TvId is not null && left.TvId == right.TvId)
            || (left.CollectionId is not null && left.CollectionId == right.CollectionId)
            || (left.SpecialId is not null && left.SpecialId == right.SpecialId)
        );
}
