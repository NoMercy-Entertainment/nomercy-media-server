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

using NoMercy.Api.DTOs.Music;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Services.Music;

internal static class MusicShuffleOrder
{
    public static List<PlaylistTrackDto> Mixed(List<PlaylistTrackDto> tracks)
    {
        PlaylistTrackDto[] mixed = [.. tracks];
        Random.Shared.Shuffle(mixed);
        return [.. mixed];
    }

    // A sort, so no entry is lost or doubled. A track queued twice takes one place per entry.
    public static List<PlaylistTrackDto> InListOrder(
        List<PlaylistTrackDto> tracks,
        List<PlaylistTrackDto> orderBeforeShuffle,
        Guid? playingId
    )
    {
        Dictionary<Guid, Queue<int>> places = orderBeforeShuffle
            .QueueAfter(track => track.Id == playingId)
            .Index()
            .GroupBy(place => place.Item.Id, place => place.Index)
            .ToDictionary(sameTrack => sameTrack.Key, sameTrack => new Queue<int>(sameTrack));

        return
        [
            .. tracks.OrderBy(track =>
                places.GetValueOrDefault(track.Id) switch
                {
                    { } free when free.TryDequeue(out int place) => place,
                    _ => int.MaxValue,
                }
            ),
        ];
    }
}
