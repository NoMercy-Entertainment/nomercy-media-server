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

namespace NoMercy.Api.Services.Subtitles;

/// <summary>Every event on screen from a position up to, not including, <see cref="ToMs"/>.</summary>
public sealed record SubtitleWindow(
    long ToMs,
    bool More,
    bool OverCap,
    IReadOnlyList<SubtitleIndexEntry> Events
)
{
    public static SubtitleWindow Select(
        IReadOnlyList<SubtitleIndexEntry> events,
        long fromMs,
        SubtitleWindowSettings settings
    )
    {
        long to = fromMs + settings.WindowMs;
        List<SubtitleIndexEntry> picked =
        [
            .. events.Where(entry => entry.StartMs <= fromMs && entry.EndMs > fromMs),
        ];
        // A moment is never split, so the cap counts only what starts later: the player moves on.
        bool overCap = picked.Sum(entry => (long)entry.DataBytes) > settings.WindowBytes;

        long bytes = 0;
        foreach (
            IGrouping<long, SubtitleIndexEntry> start in events
                .Where(entry => entry.StartMs > fromMs && entry.StartMs < to)
                .GroupBy(entry => entry.StartMs)
                .OrderBy(group => group.Key)
        )
        {
            bytes += start.Sum(entry => (long)entry.DataBytes);
            if (bytes > settings.WindowBytes)
            {
                to = start.Key;
                break;
            }

            picked.AddRange(start);
        }

        return new(
            to,
            events.Any(entry => entry.StartMs >= to),
            overCap,
            [.. picked.OrderBy(entry => entry.Number)]
        );
    }
}
