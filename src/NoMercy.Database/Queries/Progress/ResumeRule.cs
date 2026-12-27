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

using System.Globalization;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Progress;

/// <summary>The item of a playlist to start, by the id the playlist gives it, and the second to start it at.</summary>
public sealed record ResumePoint(int ItemId, int Seconds);

/// <summary>One item of a playlist, in playlist order, with what the user last did in it.</summary>
public sealed record PlaylistEntry(int ItemId, int DurationSeconds, int? Seconds, string? PlayedAt);

/// <summary>Turns the files a query read into the playlist.</summary>
public static class Playlist
{
    /// <summary>One entry per item, from its newest file as today's playlist picks the file, in playlist order.</summary>
    public static List<PlaylistEntry> InOrder(IEnumerable<PlaylistFile> files) =>
        [
            .. files
                .GroupBy(played =>
                    (
                        played.File.AfterTheRest,
                        played.File.Date,
                        played.File.Place,
                        played.File.ItemId
                    )
                )
                .OrderBy(item => item.Key.AfterTheRest)
                .ThenBy(item => item.Key.Date)
                .ThenBy(item => item.Key.Place)
                .Select(item => item.MaxBy(played => played.File.FileId)!)
                .Select(played => new PlaylistEntry(
                    played.File.ItemId,
                    played.File.Duration.ToSeconds(),
                    played.Seconds,
                    played.PlayedAt
                )),
        ];
}

/// <summary>
/// The continue-watching rule of the players: the item played last wins; past the rollover
/// percent the next item starts fresh; a playlist never played starts at its first item.
/// </summary>
public static class ResumeRule
{
    private const double FullyWatched = 100;

    public static ResumePoint? Pick(IReadOnlyList<PlaylistEntry> items, int rolloverPercent)
    {
        if (items.Count == 0)
            return null;

        PlaylistEntry? last = items
            .Where(item => item.PlayedAt is not null)
            .MaxBy(item => PlayedTicks(item.PlayedAt));
        if (last is null)
            return new(items[0].ItemId, 0);

        if (WatchedPercent(last) > rolloverPercent)
        {
            // The last item has nothing after it: it starts again.
            int next = Math.Min(items.ToList().IndexOf(last) + 1, items.Count - 1);

            return new(items[next].ItemId, 0);
        }

        return StoppedAt(last);
    }

    /// <summary>One item, where the user stopped in it; past the rollover percent it starts again.</summary>
    public static ResumePoint? At(
        IReadOnlyList<PlaylistEntry> items,
        int itemId,
        int rolloverPercent
    )
    {
        if (items.FirstOrDefault(item => item.ItemId == itemId) is not { } named)
            return null;
        if (WatchedPercent(named) > rolloverPercent)
            return new(itemId, 0);

        return StoppedAt(named);
    }

    private static ResumePoint StoppedAt(PlaylistEntry item) =>
        new(item.ItemId, Math.Max(item.Seconds ?? 0, 0));

    // A date nobody can read sorts last, so it never beats a play with a known time.
    private static long PlayedTicks(string? playedAt)
    {
        bool read = DateTime.TryParse(
            playedAt,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out DateTime when
        );

        return read switch
        {
            true => when.Ticks,
            false => long.MinValue,
        };
    }

    // An unknown length counts as not watched, as the players do.
    private static double WatchedPercent(PlaylistEntry item)
    {
        if (item.DurationSeconds <= 0)
            return 0;

        return Math.Min(FullyWatched, (item.Seconds ?? 0) * FullyWatched / item.DurationSeconds);
    }
}
