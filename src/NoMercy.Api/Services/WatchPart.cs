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
using NoMercy.Database.Queries.Paging;

namespace NoMercy.Api.Services;

/// <summary>A stretch of a playlist, as the cursor of the watch items call carries it.</summary>
internal sealed record WatchPart(int Offset, int Count)
{
    public string Cursor =>
        PageMark.Of(string.Create(CultureInfo.InvariantCulture, $"{Offset}:{Count}"));

    /// <summary>Null for no cursor or one that holds no stretch; a part never exceeds the part size.</summary>
    public static WatchPart? Read(string? cursor, int partSize)
    {
        string[] place = PageMark.PlaceOf(cursor).Split(':');
        if (
            place.Length != 2
            || !int.TryParse(place[0], CultureInfo.InvariantCulture, out int offset)
            || !int.TryParse(place[1], CultureInfo.InvariantCulture, out int count)
            || offset < 0
            || count < 1
        )
            return null;

        return new(offset, Math.Min(count, partSize));
    }

    public WatchPart? Next(int total, int partSize) =>
        ((long)Offset + Count < total) switch
        {
            true => new(Offset + Count, partSize),
            false => null,
        };

    // The part before never overlaps this one.
    public WatchPart? Previous(int partSize)
    {
        if (Offset == 0)
            return null;

        int from = Math.Max(0, Offset - partSize);

        return new(from, Offset - from);
    }
}
